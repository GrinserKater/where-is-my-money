using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The list of accounts: it prepares the database first (the screen shows that meanwhile), reads the accounts through the agent of
/// Core and lists them. When something goes wrong it says so and can be asked to try again.
/// </summary>
public partial class AccountListViewModel : ViewModelBase
{
    private readonly IAccountAgent _accountAgent;
    private readonly Func<Task>    _prepareDatabase;

    /// <param name="accountAgent">Reads the accounts.</param>
    /// <param name="prepareDatabase">Creates and migrates the database; the app runs it off the UI thread.</param>
    public AccountListViewModel(IAccountAgent accountAgent, Func<Task> prepareDatabase)
    {
        _accountAgent    = accountAgent;
        _prepareDatabase = prepareDatabase;
    }

    public ObservableCollection<AccountListItem> Accounts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    /// <summary>The accounts were read and there is none.</summary>
    public bool IsEmpty => !IsLoading && !HasError && Accounts.Count == 0;

    [RelayCommand]
    private async Task Load()
    {
        Error     = null;
        IsLoading = true;
        try
        {
            await _prepareDatabase();

            var result = await _accountAgent.FetchAllAccountsAsync();
            if (!result.IsSuccess)
            {
                Error = "Failed to read the accounts. Please try again.";
                return;
            }

            Accounts.Clear();
            foreach (var account in result.Value ?? [])
                Accounts.Add(new AccountListItem(account.Name, account.Currency.Code));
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
}
