using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.Search;
using WhereIsMyMoney.Desktop.Services;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class MainViewModel(
    IAccountAgent accountAgent,
    IAccountGroupAgent groupAgent,
    ICurrencyAgent currencyAgent,
    ITransactionAgent transactionAgent,
    ICategoryAgent categoryAgent,
    ICounterpartyAgent counterpartyAgent,
    ITagAgent tagAgent,
    IReportAgent reportAgent,
    ITransactionImportAgent importAgent,
    IDebitAndCreditImportAgent debitAndCreditImportAgent,
    IFilePicker filePicker,
    IFileRevealer fileRevealer,
    TimeProvider time) : ViewModelBase
{
    private readonly IAccountAgent      _accountAgent      = accountAgent;
    private readonly IAccountGroupAgent _groupAgent        = groupAgent;
    private readonly ICurrencyAgent     _currencyAgent     = currencyAgent;
    private readonly ITransactionAgent  _transactionAgent  = transactionAgent;
    private readonly ICategoryAgent     _categoryAgent     = categoryAgent;
    private readonly ICounterpartyAgent _counterpartyAgent = counterpartyAgent;
    private readonly ITagAgent          _tagAgent          = tagAgent;
    private readonly IReportAgent       _reportAgent       = reportAgent;
    private readonly ITransactionImportAgent _importAgent     = importAgent;
    private readonly IDebitAndCreditImportAgent _debitAndCreditImportAgent = debitAndCreditImportAgent;
    private readonly IFilePicker        _filePicker        = filePicker;
    private readonly IFileRevealer      _fileRevealer      = fileRevealer;

    private IReadOnlyList<Currency>     _availableCurrencies = [];
    private IReadOnlyList<AccountGroup> _availableGroups     = [];
    private TransactionFilterState?     _filterState;

    /// <summary>The period that the reports count: one for all of them, so it stays when another report is opened.</summary>
    private readonly ReportPeriodSelection _reportPeriod = new(time);

    /// <summary>The filters of the reports: one for all of them, so they stay when another report is opened.</summary>
    private readonly ReportFilters _reportFilters = new();

    /// <summary>How the reports show their figures, as a list or as a chart: one choice for all of them, so it stays when another report is opened.</summary>
    private readonly ReportDisplay _reportDisplay = new();

    /// <summary>The last reading of the categories for the filters of the reports (to wait for it).</summary>
    public Task ReportFiltersTask { get; private set; } = Task.CompletedTask;

    private readonly UiPreferencesStore _uiPrefsStore = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverlayVisible))]
    [NotifyCanExecuteChangedFor(nameof(OpenAddAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenCategoriesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenCounterpartiesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenTagsCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDrainByCategoryCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDrainByPlaceCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenGainByCategoryCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenGainByPayerCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDrainVsGainCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddTransactionToAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportTransactionsToAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(ShowAboutCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportFromDebitAndCreditCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(UndoTransactionDeleteCommand))]
    public partial ViewModelBase? ActiveOverlay { get; set; }

    /// <summary>An open overlay is modal: nothing else may open another one or change the data underneath it.</summary>
    private bool CanOpenOverlay() => !IsOverlayVisible;

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    /// <summary>A report that is closed no longer follows the period of the reports.</summary>
    partial void OnCurrentPageChanged(ViewModelBase? oldValue, ViewModelBase? newValue) => (oldValue as ReportViewModelBase)?.Dispose();

    [ObservableProperty]
    public partial AccountRowViewModel? SelectedAccount { get; set; }

    /// <summary>The row of the open account is highlighted in the sidebar, no other row is.</summary>
    partial void OnSelectedAccountChanged(AccountRowViewModel? oldValue, AccountRowViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    [ObservableProperty]
    public partial bool AreTotalsVisible { get; set; } = true;

    /// <summary>The sums of the balances of the accounts per currency, the widget "Total by currency" of the sidebar.</summary>
    public ObservableCollection<CurrencyTotalViewModel> CurrencyTotals { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotAddingGroup))]
    public partial bool IsAddingGroup { get; set; }

    [ObservableProperty]
    public partial string NewGroupName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasHiddenAccounts { get; set; }

    [ObservableProperty]
    public partial bool HasArchivedAccounts { get; set; }

    [ObservableProperty]
    public partial bool IsHiddenSectionExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsArchivedSectionExpanded { get; set; }

    public bool IsNotAddingGroup => !IsAddingGroup;

    public bool   IsOverlayVisible => ActiveOverlay is not null;

    [ObservableProperty]
    public partial string? Error { get; set; }

    public ObservableCollection<AccountGroupViewModel>  Groups          { get; } = [];
    public ObservableCollection<AccountRowViewModel>    HiddenAccounts  { get; } = [];
    public ObservableCollection<AccountRowViewModel>    ArchivedAccounts { get; } = [];

    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private void OpenAddAccount()
    {
        ActiveOverlay = new AddEditAccountViewModel(
            _accountAgent,
            _groupAgent,
            OnOverlayClosed,
            _availableGroups,
            _availableCurrencies);
    }

    [RelayCommand]
    private void CloseOverlay()
    {
        if (ActiveOverlay is AddEditTransactionViewModel atvm && atvm.CloseOpenSuggestions())
            return;
        if (ActiveOverlay is DebitAndCreditImportViewModel import)
        {
            // It does not close while it imports, and after an import it asks for the reload that its own "OK" asks for.
            _ = import.CloseCommand.ExecuteAsync(null);
            return;
        }
        ActiveOverlay = null;
    }

    /// <summary>The "Account → Import → From Debit&amp;Credit…" item of the menu.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private async Task ImportFromDebitAndCredit()
    {
        var window = new DebitAndCreditImportViewModel(
            _debitAndCreditImportAgent, _filePicker, _fileRevealer,
            onClose: () => ActiveOverlay = null,
            onImported: LoadAsync);
        ActiveOverlay = window;
        await window.LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private async Task OpenCategories()
    {
        var vm = new CategoryManagementViewModel(_categoryAgent, () =>
        {
            ActiveOverlay = null;
            // the categories may have been added, renamed, archived or deleted: the filters of the reports offer what is there now
            ReportFiltersTask = LoadReportFiltersAsync();
        });
        ActiveOverlay = vm;
        await vm.LoadAsync();
    }

    /// <summary>The "Reports | Drain | By category" item of the application menu.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private Task OpenDrainByCategory() => OpenReport(new DrainByCategoryViewModel(_reportAgent, _reportPeriod, _reportFilters, _reportDisplay));

    /// <summary>The "Reports | Drain | By place" item of the application menu.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private Task OpenDrainByPlace() => OpenReport(new DrainByPlaceViewModel(_reportAgent, _reportPeriod, _reportFilters, _reportDisplay));

    /// <summary>The "Reports | Gain | By category" item of the application menu.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private Task OpenGainByCategory() => OpenReport(new GainByCategoryViewModel(_reportAgent, _reportPeriod, _reportFilters, _reportDisplay));

    /// <summary>The "Reports | Gain | By payer" item of the application menu.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private Task OpenGainByPayer() => OpenReport(new GainByPayerViewModel(_reportAgent, _reportPeriod, _reportFilters, _reportDisplay));

    /// <summary>The "Reports | Drain vs Gain" item of the application menu.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private Task OpenDrainVsGain() => OpenReport(new DrainVsGainViewModel(_reportAgent, _reportPeriod, _reportFilters, _reportDisplay));

    /// <summary>A report takes the main area; no account is open then.</summary>
    private async Task OpenReport(ReportViewModelBase report)
    {
        // The search and the filters of the open account wait for the next one, as they do when another account is opened.
        if (CurrentPage is TransactionListViewModel previous)
            _filterState = previous.CaptureFilterState();
        SelectedAccount = null;
        CurrentPage = report;
        if (report is CurrencyReportViewModelBase rows)
            rows.RowOpener = OpenReportRow;
        await LoadReportFiltersAsync();
        await report.LoadAsync();
    }

    /// <summary>The last reading of the transactions of a row of a report that was opened (to wait for it).</summary>
    public Task ReportRowTask { get; private set; } = Task.CompletedTask;

    /// <summary>A row of the open report was clicked: the list of its transactions opens over the report.</summary>
    private void OpenReportRow(ReportRowRequest request)
    {
        if (IsOverlayVisible)
            return;

        var list = new ReportRowTransactionsViewModel(
            request, _reportAgent, _categoryAgent, _counterpartyAgent, _tagAgent, AccountNameOf, () => ActiveOverlay = null);
        ActiveOverlay = list;
        ReportRowTask = list.LoadAsync();
    }

    /// <summary>Reads the categories and the tags that the filters of the reports offer; what cannot be read, the filters keep as it is.</summary>
    private async Task LoadReportFiltersAsync()
    {
        var categories = await _categoryAgent.FetchAllAsync();
        if (categories.IsSuccess)
            _reportFilters.Load(categories.Value!);

        var tags = await _tagAgent.FetchAllAsync();
        if (tags.IsSuccess)
            _reportFilters.LoadTags(tags.Value!);
    }

    /// <summary>The "About" item of the application menu.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private void ShowAbout() => ActiveOverlay = new AboutViewModel(() => ActiveOverlay = null);

    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private async Task OpenTags()
    {
        var vm = new TagManagementViewModel(_tagAgent, () =>
        {
            ActiveOverlay = null;
            // the tags may have been added, renamed, archived or deleted: the filters of the reports offer what is there now
            ReportFiltersTask = LoadReportFiltersAsync();
        });
        ActiveOverlay = vm;
        await vm.LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private async Task OpenCounterparties()
    {
        var vm = new CounterpartiesViewModel(_counterpartyAgent, () => ActiveOverlay = null);
        ActiveOverlay = vm;
        await vm.LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private async Task UndoTransactionDelete()
    {
        if (CurrentPage is TransactionListViewModel vm)
            await vm.UndoDeleteCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void ToggleTotalsVisibility() => AreTotalsVisible = !AreTotalsVisible;

    /// <summary>Opens the account and its new-transaction dialog (the "Add transaction…" item of the account menu).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private async Task AddTransactionToAccount(AccountRowViewModel row)
    {
        await SelectAccount(row);
        if (CurrentPage is TransactionListViewModel page)
            await page.OpenAddTransactionCommand.ExecuteAsync(null);
    }

    /// <summary>
    /// The "Import transactions from JSON…" item of the account menu: opens the dialog in which the JSON is pasted or loaded
    /// from a file. Nothing happens to the account before the user presses "Inspect", and nothing is stored before the user
    /// confirms in the preview.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private Task ImportTransactionsToAccount(AccountRowViewModel row)
    {
        Error = null;
        ImportInputViewModel? input = null;
        input = new ImportInputViewModel(_filePicker, text => InspectImportAsync(input!, row, text), () => ActiveOverlay = null);
        ActiveOverlay = input;
        return Task.CompletedTask;
    }

    /// <summary>Opens the account and shows what importing the text would do; returns the message to show in the dialog when that fails.</summary>
    private async Task<string?> InspectImportAsync(ImportInputViewModel input, AccountRowViewModel row, string text)
    {
        var prepared = await _importAgent.PrepareAsync(row.Id, text);

        // The user may have closed the dialog meanwhile.
        if (!ReferenceEquals(ActiveOverlay, input))
            return null;

        if (!prepared.IsSuccess)
            return "Failed to read the data for the import. Please try again.";

        // Opening the account closes the dialog; the preview follows it.
        await SelectAccount(row);
        ActiveOverlay = new ImportTransactionsViewModel(
            row.Name, row.CurrencyCode, prepared.Value!, _importAgent,
            onClose: () => ActiveOverlay = null,
            onImported: ReloadAfterImportAsync);
        return null;
    }

    private async Task ReloadAfterImportAsync()
    {
        if (CurrentPage is TransactionListViewModel page)
            await page.ReloadAfterImportAsync();
        else
            await RefreshAccountBalancesAsync();
    }

    [RelayCommand]
    private async Task SelectAccount(AccountRowViewModel account)
    {
        ActiveOverlay = null;
        SelectedAccount = account;
        // The search and the filters stay while another account is opened.
        if (CurrentPage is TransactionListViewModel previous)
            _filterState = previous.CaptureFilterState();
        var page = new TransactionListViewModel(
            account.Id, account.Name, account.CurrencyCode,
            account.InitialBalance, account.IsArchived,
            _transactionAgent, _currencyAgent,
            showOverlay: vm => ActiveOverlay = vm,
            onDataChanged: async balance =>
            {
                if (SelectedAccount is not null) SelectedAccount.Balance = balance;
                // A transfer also changes the other account, and the totals per currency.
                await RefreshAccountBalancesAsync();
            },
            categoryAgent: _categoryAgent,
            counterpartyAgent: _counterpartyAgent,
            tagAgent: _tagAgent,
            accountNameOf: AccountNameOf,
            accountsProvider: AccountPickers);
        if (_filterState is not null)
            page.RestoreFilterState(_filterState);
        CurrentPage = page;
        await page.LoadAsync();
    }

    /// <summary>The "Delete account" item of the menu of an account: asks first, what would be deleted with it.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOverlay))]
    private async Task DeleteAccountAsync(AccountRowViewModel row)
    {
        Error = null;
        var info = await _accountAgent.DescribeDeletionAsync(row.Id);
        if (!info.IsSuccess)
        {
            Error = "Failed to read the account. Please try again.";
            return;
        }

        ActiveOverlay = new ConfirmDeleteAccountViewModel(
            row.Name, info.Value!,
            onConfirm: async () =>
            {
                ActiveOverlay = null;
                await DeleteConfirmedAccountAsync(row);
            },
            onCancel: () => ActiveOverlay = null);
    }

    private async Task DeleteConfirmedAccountAsync(AccountRowViewModel row)
    {
        // The account that replaces the open one is chosen before the sidebar changes.
        var wasOpen   = SelectedAccount?.Id == row.Id;
        var successor = AccountSuccessor.Find(row.Id, SidebarBlocks());

        var result = await _accountAgent.DeleteAccountAsync(ToAccount(row));
        if (!result.IsSuccess)
        {
            Error = "Failed to delete account. Please try again.";
            return;
        }

        await LoadAsync();
        if (wasOpen)
            await OpenInsteadOfDeletedAsync(successor);
    }

    /// <summary>The lists of the sidebar from the top down: the groups, the hidden accounts, the archived ones.</summary>
    private List<SidebarBlock> SidebarBlocks() => Groups
        .Select(g => new SidebarBlock(SidebarSection.NotHidden, g.Accounts.Select(a => a.Id).ToList()))
        .Append(new SidebarBlock(SidebarSection.Hidden, HiddenAccounts.Select(a => a.Id).ToList()))
        .Append(new SidebarBlock(SidebarSection.Archived, ArchivedAccounts.Select(a => a.Id).ToList()))
        .ToList();

    /// <summary>Opens the account that replaces the deleted open one (its group or section is expanded to show it), or empties the main area.</summary>
    private async Task OpenInsteadOfDeletedAsync(Guid? successor)
    {
        var next = AllAccountRows().FirstOrDefault(r => r.Id == successor);
        if (next is null)
        {
            SelectedAccount = null;
            CurrentPage     = null;
            return;
        }

        foreach (var group in Groups.Where(g => g.Accounts.Contains(next)))
            group.IsExpanded = true;
        if (HiddenAccounts.Contains(next))   IsHiddenSectionExpanded   = true;
        if (ArchivedAccounts.Contains(next)) IsArchivedSectionExpanded = true;

        await SelectAccount(next);
    }

    [RelayCommand]
    private async Task OpenEditAccountAsync(AccountRowViewModel row)
    {
        Error = null;
        var result = await _accountAgent.FetchAccountByIdAsync(row.Id);
        if (!result.IsSuccess || result.Value is null) return;

        ActiveOverlay = new AddEditAccountViewModel(
            _accountAgent,
            _groupAgent,
            OnOverlayClosed,
            _availableGroups,
            _availableCurrencies,
            result.Value,
            _transactionAgent,
            currentBalance: row.Balance);
    }

    [RelayCommand]
    private async Task HideAccountAsync(AccountRowViewModel row)
    {
        Error = null;
        var result = await _accountAgent.UpdateAccountAsync(ToAccount(row) with { IsHidden = true });
        if (result.IsSuccess) await LoadAsync();
        else Error = "Failed to hide account. Please try again.";
    }

    [RelayCommand]
    private async Task UnhideAccountAsync(AccountRowViewModel row)
    {
        Error = null;
        var result = await _accountAgent.UpdateAccountAsync(ToAccount(row) with { IsHidden = false });
        if (result.IsSuccess) await LoadAsync();
        else Error = "Failed to show account. Please try again.";
    }

    [RelayCommand]
    private async Task ArchiveAccountAsync(AccountRowViewModel row)
    {
        Error = null;
        var result = await _accountAgent.UpdateAccountAsync(ToAccount(row) with { IsArchived = true });
        if (result.IsSuccess) await LoadAsync();
        else Error = "Failed to archive account. Please try again.";
    }

    [RelayCommand]
    private async Task UnarchiveAccountAsync(AccountRowViewModel row)
    {
        Error = null;
        var result = await _accountAgent.UpdateAccountAsync(ToAccount(row) with { IsArchived = false });
        if (result.IsSuccess) await LoadAsync();
        else Error = "Failed to unarchive account. Please try again.";
    }

    [RelayCommand]
    private void ToggleHiddenSection() => IsHiddenSectionExpanded = !IsHiddenSectionExpanded;

    [RelayCommand]
    private void ToggleArchivedSection() => IsArchivedSectionExpanded = !IsArchivedSectionExpanded;

    [RelayCommand]
    private void StartAddGroup()
    {
        NewGroupName = string.Empty;
        IsAddingGroup = true;
    }

    [RelayCommand]
    private async Task ConfirmNewGroupAsync()
    {
        var name = FieldLimit.Cut(NewGroupName.Trim(), AccountGroup.MaxNameLength);
        IsAddingGroup = false;
        NewGroupName = string.Empty;
        if (string.IsNullOrEmpty(name)) return;

        Error = null;
        var result = await _groupAgent.AddAsync(new AccountGroup { Id = Guid.NewGuid(), Name = name });
        if (result.IsSuccess)
            await LoadAsync();
        else
            Error = "Failed to create group. Please try again.";
    }

    [RelayCommand]
    private void CancelNewGroup()
    {
        IsAddingGroup = false;
        NewGroupName = string.Empty;
    }

    private void OnOverlayClosed()
    {
        ActiveOverlay = null;
        _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        var groupsResult     = await _groupAgent.FetchAllAsync();
        var accountsResult   = await _accountAgent.FetchAllAccountsAsync();
        var currenciesResult = await _currencyAgent.FetchAllCurrenciesAsync();
        var txSumsResult     = await _transactionAgent.FetchTransactionSumsByAccountAsync();
        var txSums           = txSumsResult.IsSuccess
            ? txSumsResult.Value!
            : (IReadOnlyDictionary<Guid, decimal>)new Dictionary<Guid, decimal>();

        if (currenciesResult.IsSuccess)
            _availableCurrencies = currenciesResult.Value!;

        if (!accountsResult.IsSuccess) return;

        var accounts = accountsResult.Value!;
        var dbGroups = groupsResult.IsSuccess ? groupsResult.Value! : [];
        _availableGroups = dbGroups;

        var activeAccounts   = accounts.Where(a => !a.IsHidden && !a.IsArchived).ToList();
        var hiddenAccounts   = accounts.Where(a => a.IsHidden).ToList();
        var archivedAccounts = accounts.Where(a => a.IsArchived && !a.IsHidden).ToList();

        var activeByGroup = activeAccounts.ToLookup(a => a.Group?.Id);

        // First load: read from file. Subsequent loads: use current in-memory state.
        bool isFirstLoad = Groups.Count == 0;
        HashSet<Guid> collapsedGroupIds;
        if (isFirstLoad)
        {
            var prefs = _uiPrefsStore.Load();
            collapsedGroupIds         = prefs.CollapsedGroupIds;
            IsHiddenSectionExpanded   = prefs.IsHiddenSectionExpanded;
            IsArchivedSectionExpanded = prefs.IsArchivedSectionExpanded;
        }
        else
        {
            collapsedGroupIds = Groups
                .Where(g => !g.IsExpanded)
                .Select(g => g.Id)
                .ToHashSet();
        }

        var previouslyHadHidden   = HasHiddenAccounts;
        var previouslyHadArchived = HasArchivedAccounts;

        Groups.Clear();

        var ungrouped = new AccountGroupViewModel { Id = Guid.Empty, Name = "Ungrouped" };
        ungrouped.IsExpanded = !collapsedGroupIds.Contains(Guid.Empty);
        ungrouped.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AccountGroupViewModel.IsExpanded))
                SaveUiPreferences();
        };
        foreach (var account in activeByGroup[null].OrderBy(a => a.SortOrder))
            ungrouped.Accounts.Add(ToRow(account, txSums));
        Groups.Add(ungrouped);

        foreach (var group in dbGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Name))
        {
            var vm = CreateGroupVm(group);
            vm.IsExpanded = !collapsedGroupIds.Contains(group.Id);
            foreach (var account in activeByGroup[group.Id].OrderBy(a => a.SortOrder))
                vm.Accounts.Add(ToRow(account, txSums));
            Groups.Add(vm);
        }

        HiddenAccounts.Clear();
        foreach (var account in hiddenAccounts.OrderBy(a => a.SortOrder))
            HiddenAccounts.Add(ToRow(account, txSums));

        ArchivedAccounts.Clear();
        foreach (var account in archivedAccounts.OrderBy(a => a.SortOrder))
            ArchivedAccounts.Add(ToRow(account, txSums));

        HasHiddenAccounts   = HiddenAccounts.Count  > 0;
        HasArchivedAccounts = ArchivedAccounts.Count > 0;

        // Auto-expand section only the first time an account lands there (not on startup)
        if (!isFirstLoad)
        {
            if (!previouslyHadHidden   && HasHiddenAccounts)   IsHiddenSectionExpanded   = true;
            if (!previouslyHadArchived && HasArchivedAccounts) IsArchivedSectionExpanded = true;
        }

        UpdateCurrencyTotals();

        // the filters of the reports offer the accounts of the sidebar; a deleted account leaves the filter
        _reportFilters.LoadAccounts(AllAccountRows()
            .Select(r => new AccountChoice(r.Id, r.Name, r.CurrencyCode, r.IsHidden, r.IsArchived))
            .ToList());

        // and the currencies of those accounts (hidden and archived ones too), with their names; a currency that no account has leaves the filter
        _reportFilters.LoadCurrencies(AllAccountRows()
            .Select(r => r.CurrencyCode)
            .Distinct()
            .Select(code => new CurrencyChoice(code, _availableCurrencies.FirstOrDefault(c => c.Code == code)?.Name ?? string.Empty))
            .ToList());

        if (SelectedAccount is not null && CurrentPage is TransactionListViewModel)
        {
            var id       = SelectedAccount.Id;
            var freshRow = Groups.SelectMany(g => g.Accounts).FirstOrDefault(r => r.Id == id)
                           ?? HiddenAccounts.FirstOrDefault(r => r.Id == id)
                           ?? ArchivedAccounts.FirstOrDefault(r => r.Id == id);
            if (freshRow is not null)
                await SelectAccount(freshRow);
        }
        else if (CurrentPage is ReportViewModelBase report)
        {
            // An import, a deletion of an account or an edit changed what the open report adds up.
            await report.LoadAsync();
        }
    }

    private IEnumerable<AccountRowViewModel> AllAccountRows() =>
        Groups.SelectMany(g => g.Accounts).Concat(HiddenAccounts).Concat(ArchivedAccounts);

    /// <summary>The accounts a transfer can be made between (the transaction dialog drops the archived ones).</summary>
    private IReadOnlyList<AccountPickerItem> AccountPickers() => AllAccountRows()
        .Select(r => new AccountPickerItem(r.Id, r.Name, r.CurrencyCode, r.IsArchived))
        .ToList();

    private string? AccountNameOf(Guid accountId) => AllAccountRows().FirstOrDefault(r => r.Id == accountId)?.Name;

    /// <summary>Recomputes the balance of every account in the sidebar and the totals per currency from the stored transactions.</summary>
    public async Task RefreshAccountBalancesAsync()
    {
        var sums = await _transactionAgent.FetchTransactionSumsByAccountAsync();
        if (!sums.IsSuccess) return;

        var rows = AllAccountRows().ToList();
        foreach (var row in rows)
            row.Balance = row.InitialBalance + sums.Value!.GetValueOrDefault(row.Id, 0m);

        UpdateCurrencyTotals();
    }

    /// <summary>Brings the list of the sums per currency up to date; a list that is already right is left alone (the widget keeps its scroll position).</summary>
    private void UpdateCurrencyTotals()
    {
        var totals = TotalsByCurrency.Compute(AllAccountRows());
        if (CurrencyTotals.SequenceEqual(totals)) return;

        CurrencyTotals.Clear();
        foreach (var total in totals)
            CurrencyTotals.Add(total);
    }

    private AccountGroupViewModel CreateGroupVm(AccountGroup group)
    {
        var vm = new AccountGroupViewModel { Id = group.Id, Name = group.Name };
        vm.OnRenameConfirmed = (g, name) => _ = RenameGroupAsync(g, name);
        vm.OnDeleteRequested = g => _ = DeleteGroupAsync(g);
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AccountGroupViewModel.IsExpanded))
                SaveUiPreferences();
        };
        return vm;
    }

    partial void OnIsHiddenSectionExpandedChanged(bool value)   => SaveUiPreferences();
    partial void OnIsArchivedSectionExpandedChanged(bool value) => SaveUiPreferences();

    private void SaveUiPreferences()
    {
        _uiPrefsStore.Save(new UiPreferences
        {
            CollapsedGroupIds         = Groups.Where(g => !g.IsExpanded).Select(g => g.Id).ToHashSet(),
            IsHiddenSectionExpanded   = IsHiddenSectionExpanded,
            IsArchivedSectionExpanded = IsArchivedSectionExpanded,
        });
    }

    private async Task RenameGroupAsync(AccountGroupViewModel vm, string newName)
    {
        Error = null;
        var result = await _groupAgent.UpdateAsync(new AccountGroup { Id = vm.Id, Name = newName });
        if (result.IsSuccess)
            await LoadAsync();
        else
            Error = "Failed to rename group. Please try again.";
    }

    private async Task DeleteGroupAsync(AccountGroupViewModel vm)
    {
        Error = null;
        var result = await _groupAgent.DeleteAsync(new AccountGroup { Id = vm.Id, Name = vm.Name });
        if (result.IsSuccess)
            await LoadAsync();
        else
            Error = "Failed to delete group. Please try again.";
    }

    private AccountRowViewModel ToRow(Account account, IReadOnlyDictionary<Guid, decimal> txSums)
    {
        var row = new AccountRowViewModel
        {
            Id             = account.Id,
            Name           = account.Name,
            CurrencyCode   = account.Currency.Code,
            InitialBalance = account.InitialBalance,
            Balance        = account.InitialBalance + txSums.GetValueOrDefault(account.Id, 0m),
            Icon           = account.Icon,
            Color        = account.Color,
            IsHidden     = account.IsHidden,
            IsArchived   = account.IsArchived,
            SortOrder    = account.SortOrder,
            GroupId      = account.Group?.Id,
        };
        if (!account.IsArchived)
        {
            row.AddTransactionCommand     = new RelayCommand(() => AddTransactionToAccountCommand.Execute(row));
            row.ImportTransactionsCommand = new RelayCommand(() => ImportTransactionsToAccountCommand.Execute(row));
        }
        row.EditCommand      = new RelayCommand(() => OpenEditAccountCommand.Execute(row));
        row.DeleteCommand    = new RelayCommand(() => DeleteAccountCommand.Execute(row));
        row.HideCommand      = new RelayCommand(() => HideAccountCommand.Execute(row));
        row.UnhideCommand    = new RelayCommand(() => UnhideAccountCommand.Execute(row));
        row.ArchiveCommand   = new RelayCommand(() => ArchiveAccountCommand.Execute(row));
        row.UnarchiveCommand = new RelayCommand(() => UnarchiveAccountCommand.Execute(row));
        return row;
    }

    public async Task ReorderGroupAccountsAsync(IReadOnlyList<AccountRowViewModel> reordered)
    {
        var accounts = reordered
            .Select((row, idx) => ToAccount(row) with { SortOrder = idx })
            .ToList();
        var result = await _accountAgent.ReorderAccountsAsync(accounts);
        if (result.IsSuccess) await LoadAsync();
        else Error = "Failed to reorder accounts. Please try again.";
    }

    private static Account ToAccount(AccountRowViewModel row) => new()
    {
        Id             = row.Id,
        Name           = row.Name,
        Currency       = new Currency { Code = row.CurrencyCode },
        InitialBalance = row.InitialBalance,
        Color          = row.Color,
        Icon           = row.Icon,
        IsHidden       = row.IsHidden,
        IsArchived     = row.IsArchived,
        SortOrder      = row.SortOrder,
        Group          = row.GroupId.HasValue ? new AccountGroup { Id = row.GroupId.Value } : null,
    };
}
