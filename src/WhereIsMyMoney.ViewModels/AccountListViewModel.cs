using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>An action that the sheet of an account offers: its label, and the command that closes the sheet and does it.</summary>
public sealed class AccountAction
{
    public AccountAction(string label, Func<Task> run, bool isDanger = false)
    {
        Label     = label;
        IsDanger  = isDanger;
        Command   = new AsyncRelayCommand(run);
    }

    public string Label { get; }

    /// <summary>The action is a destructive one (the sheet shows it in red).</summary>
    public bool IsDanger { get; }

    public IAsyncRelayCommand Command { get; }
}

/// <summary>
/// The list of accounts: it prepares the database first (the screen shows that meanwhile), reads the accounts, their groups and their
/// balances through the agents of Core, and lists the accounts in sections. When something goes wrong it says so and can be asked to try
/// again. The actions of an account (hide, archive) are offered in a sheet that opens for one account.
/// </summary>
public partial class AccountListViewModel : ViewModelBase, IBackHandler
{
    private readonly IAccountAgent      _accountAgent;
    private readonly IAccountGroupAgent _groupAgent;
    private readonly ITransactionAgent  _transactionAgent;
    private readonly Func<Task>         _prepareDatabase;

    /// <param name="accountAgent">Reads and changes the accounts.</param>
    /// <param name="groupAgent">Reads the groups (a group without accounts is listed too).</param>
    /// <param name="transactionAgent">Reads the sums of the transactions, for the balances.</param>
    /// <param name="prepareDatabase">Creates and migrates the database; the app runs it off the UI thread.</param>
    public AccountListViewModel(
        IAccountAgent accountAgent, IAccountGroupAgent groupAgent, ITransactionAgent transactionAgent, Func<Task> prepareDatabase)
    {
        _accountAgent     = accountAgent;
        _groupAgent       = groupAgent;
        _transactionAgent = transactionAgent;
        _prepareDatabase  = prepareDatabase;
    }

    /// <summary>
    /// Opens the form of an account: of a new one (null), or of the given account. The app sets it where it builds the screens; while it is
    /// not set, "add" and "edit" do nothing.
    /// </summary>
    public Action<Account?>? OpenEditor { get; set; }

    /// <summary>Opens the import of transactions from JSON into the account; the sheet of actions offers it only while the app has set this.</summary>
    public Action<AccountListItem>? OpenImport { get; set; }

    /// <summary>Opens the screen of the account (a tap on its row). The app sets it where it builds the screens; while it is not set, a tap does nothing.</summary>
    public Action<AccountListItem>? OpenAccount { get; set; }

    [RelayCommand]
    private void Open(AccountListItem item) => OpenAccount?.Invoke(item);

    /// <summary>The "+" of the list: opens the form of a new account.</summary>
    [RelayCommand]
    private void AddAccount() => OpenEditor?.Invoke(null);

    /// <summary>All the accounts, in the order of the agent.</summary>
    public ObservableCollection<AccountListItem> Accounts { get; } = [];

    /// <summary>The same accounts in sections: the groups, the accounts without a group, the hidden ones and the archived ones.</summary>
    public ObservableCollection<AccountSectionViewModel> Sections { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; set; } = true;

    /// <summary>The accounts could not be read, or the database could not be opened: the screen says so and offers to try again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    /// <summary>What went wrong with an action on a list that is shown (the banner over the list); null when nothing did.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBanner))]
    public partial string? Banner { get; set; }

    public bool HasBanner => Banner is not null;

    /// <summary>The accounts were read and there is none.</summary>
    public bool IsEmpty => !IsLoading && !HasError && Accounts.Count == 0;

    [RelayCommand]
    private async Task Load()
    {
        Error     = null;
        Banner    = null;
        IsLoading = true;
        try
        {
            await _prepareDatabase();
            var read = await ReadAccountsAsync();
            if (!read)
                Error = "Failed to read the accounts. Please try again.";
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"WhereIsMyMoney: the database could not be prepared: {exception}");
            Error = "Failed to open the database. Please try again.";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    /// <summary>Reads the accounts again, without the screen of loading: after an account was added, edited, archived or deleted.</summary>
    [RelayCommand]
    private async Task Refresh()
    {
        Banner = null;
        if (!await ReadAccountsAsync())
            Banner = "Failed to read the accounts. Please try again.";
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>The banner is read: it goes away.</summary>
    [RelayCommand]
    private void DismissBanner() => Banner = null;

    /// <summary>Moves the account to the archive; the list is read again.</summary>
    [RelayCommand]
    private Task Archive(AccountListItem item) => ChangeAsync(item, a => a with { IsArchived = true }, "Failed to archive account. Please try again.");

    /// <summary>Takes the account out of the archive; the list is read again.</summary>
    [RelayCommand]
    private Task Unarchive(AccountListItem item) => ChangeAsync(item, a => a with { IsArchived = false }, "Failed to unarchive account. Please try again.");

    /// <summary>Hides the account; it is listed among the hidden ones.</summary>
    [RelayCommand]
    private Task Hide(AccountListItem item) => ChangeAsync(item, a => a with { IsHidden = true }, "Failed to hide account. Please try again.");

    /// <summary>Shows a hidden account again.</summary>
    [RelayCommand]
    private Task Unhide(AccountListItem item) => ChangeAsync(item, a => a with { IsHidden = false }, "Failed to show account. Please try again.");

    private async Task ChangeAsync(AccountListItem item, Func<Account, Account> change, string failure)
    {
        Banner = null;
        var result = await _accountAgent.UpdateAccountAsync(change(item.Account));
        if (!result.IsSuccess)
        {
            Banner = failure;
            return;
        }

        if (!await ReadAccountsAsync())
            Banner = "Failed to read the accounts. Please try again.";
        OnPropertyChanged(nameof(IsEmpty));
    }

    // ── The sheet of actions of an account ──────────────────────────────────────────────

    /// <summary>The account whose sheet of actions is open; null when none is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActionsOpen))]
    [NotifyPropertyChangedFor(nameof(Actions))]
    public partial AccountListItem? ActionsItem { get; private set; }

    public bool IsActionsOpen => ActionsItem is not null;

    /// <summary>What can be done with the account of the sheet: a hidden account can be shown, an archived one taken out of the archive.</summary>
    public IReadOnlyList<AccountAction> Actions => ActionsItem switch
    {
        null                       => [],
        { IsHidden: true } item    => [Offer("Unhide", () => Unhide(item)), Offer("Edit account…", () => EditAsync(item)), Offer("Delete account", () => RequestDeleteAsync(item), isDanger: true)],
        { IsArchived: true } item  => [Offer("Unarchive", () => Unarchive(item))],
        var item                   => ActiveActions(item),
    };

    /// <summary>The actions of an account that is neither hidden nor archived; "Import from JSON…" is offered only when the app can do it.</summary>
    private IReadOnlyList<AccountAction> ActiveActions(AccountListItem item)
    {
        var actions = new List<AccountAction>();
        if (OpenImport is not null)
            actions.Add(Offer("Import from JSON…", () => ImportAsync(item)));
        actions.Add(Offer("Edit account…", () => EditAsync(item)));
        actions.Add(Offer("Hide", () => Hide(item)));
        actions.Add(Offer("Archive", () => Archive(item)));
        actions.Add(Offer("Delete account", () => RequestDeleteAsync(item), isDanger: true));
        return actions;
    }

    private Task ImportAsync(AccountListItem item)
    {
        OpenImport?.Invoke(item);
        return Task.CompletedTask;
    }

    // ── The question before an account is deleted ───────────────────────────────────────

    /// <summary>The question that is open over the list (what would be deleted with the account); null when none is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDeleteDialogOpen))]
    public partial DeleteAccountViewModel? DeleteDialog { get; private set; }

    public bool IsDeleteDialogOpen => DeleteDialog is not null;

    /// <summary>Asks what deleting the account would delete, and shows the question; the list is read again after the account is gone.</summary>
    private async Task RequestDeleteAsync(AccountListItem item)
    {
        Banner = null;
        var dialog = new DeleteAccountViewModel(
            _accountAgent, item.Account,
            onDeleted: () =>
            {
                DeleteDialog = null;
                _ = Refresh();
            },
            onCancel: () => DeleteDialog = null);

        DeleteDialog = dialog;
        await dialog.LoadCommand.ExecuteAsync(null);
    }

    private Task EditAsync(AccountListItem item)
    {
        OpenEditor?.Invoke(item.Account);
        return Task.CompletedTask;
    }

    /// <summary>An action of the sheet: it closes the sheet first, then does what it is.</summary>
    private AccountAction Offer(string label, Func<Task> run, bool isDanger = false) => new(label, async () =>
    {
        ActionsItem = null;
        await run();
    }, isDanger);

    /// <summary>Opens the sheet of actions of the account (a long press on its row).</summary>
    [RelayCommand]
    private void OpenActions(AccountListItem item) => ActionsItem = item;

    [RelayCommand]
    private void CloseActions() => ActionsItem = null;

    /// <summary>"Back" closes the question before a deletion when it is open, otherwise the sheet of actions.</summary>
    public bool TryGoBack()
    {
        if (DeleteDialog is not null)
        {
            DeleteDialog = null;
            return true;
        }

        if (ActionsItem is null)
            return false;

        ActionsItem = null;
        return true;
    }

    // ── Reading ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Reads the accounts, the groups and the sums of the transactions and lists them; false when the accounts cannot be read, and the list
    /// stays as it was. Groups or sums that cannot be read only leave out the empty groups or the movements of the balances, as on the desktop.
    /// </summary>
    private async Task<bool> ReadAccountsAsync()
    {
        var accounts = await _accountAgent.FetchAllAccountsAsync();
        if (!accounts.IsSuccess)
            return false;

        var groups = await _groupAgent.FetchAllAsync();
        var sums   = await _transactionAgent.FetchTransactionSumsByAccountAsync();

        var balances = sums.IsSuccess ? sums.Value! : new Dictionary<Guid, decimal>();
        var items    = (accounts.Value ?? [])
            .Select(a => new AccountListItem(a, a.InitialBalance + balances.GetValueOrDefault(a.Id)))
            .ToList();

        Accounts.Clear();
        foreach (var item in items)
            Accounts.Add(item);

        ShowSections(items, groups.IsSuccess ? groups.Value! : []);
        ActionsItem = null;
        return true;
    }

    private void ShowSections(IReadOnlyList<AccountListItem> items, IReadOnlyList<AccountGroup> groups)
    {
        var unfolded = Sections.ToDictionary(s => s.Key, s => s.IsExpanded);
        bool Expanded(string key, bool byDefault) => unfolded.TryGetValue(key, out var value) ? value : byDefault;

        var active = items.Where(i => !i.IsHidden && !i.IsArchived).ToList();

        Sections.Clear();
        foreach (var group in groups.OrderBy(g => g.SortOrder).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var key = $"group:{group.Id}";
            Sections.Add(new AccountSectionViewModel(
                key, AccountSectionKind.Group, group.Name, active.Where(i => i.Account.Group?.Id == group.Id).ToList(), Expanded(key, true)));
        }

        var groupIds    = groups.Select(g => g.Id).ToHashSet();
        var ungrouped   = active.Where(i => i.Account.Group is null || !groupIds.Contains(i.Account.Group.Id)).ToList();
        if (ungrouped.Count > 0)
            Sections.Add(new AccountSectionViewModel("ungrouped", AccountSectionKind.Ungrouped, "Ungrouped", ungrouped, Expanded("ungrouped", true)));

        var hidden = items.Where(i => i.IsHidden).ToList();
        if (hidden.Count > 0)
            Sections.Add(new AccountSectionViewModel("hidden", AccountSectionKind.Hidden, "Hidden", hidden, Expanded("hidden", false)));

        var archived = items.Where(i => i.IsArchived && !i.IsHidden).ToList();
        if (archived.Count > 0)
            Sections.Add(new AccountSectionViewModel("archived", AccountSectionKind.Archived, "Archived", archived, Expanded("archived", false)));
    }
}
