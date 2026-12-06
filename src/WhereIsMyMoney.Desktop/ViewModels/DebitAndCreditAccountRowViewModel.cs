using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Import.DebitAndCredit;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>What an account of Debit&amp;Credit can become: a new account, or an account that WIMM has.</summary>
public sealed record AccountChoiceItem(AccountChoice Choice, string Text)
{
    public override string ToString() => Text;
}

/// <summary>One account of Debit&amp;Credit in the import window: whether it is imported, into what, and what the plan says about it.</summary>
public partial class DebitAndCreditAccountRowViewModel : ViewModelBase
{
    public DebitAndCreditAccountRowViewModel(DebitAndCreditAccountInfo account, IReadOnlyList<AccountChoiceItem> choices, AccountChoiceItem selected)
    {
        Id           = account.Id;
        Name         = account.Name;
        CurrencyCode = account.CurrencyCode;
        IsHidden     = account.IsHidden;
        Choices      = choices;
        SelectedChoice = selected;
    }

    /// <summary>Tells the window that the selection or the choice has changed, so that it plans again.</summary>
    internal Action? Changed { get; set; }

    public string Id           { get; }
    public string Name         { get; }
    public string CurrencyCode { get; }
    public bool   IsHidden     { get; }

    public IReadOnlyList<AccountChoiceItem> Choices { get; }

    /// <summary>Whether there is a choice to make: an account to use besides the new one.</summary>
    public bool HasChoices => Choices.Count > 1;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    [ObservableProperty]
    public partial AccountChoiceItem SelectedChoice { get; set; }

    [ObservableProperty]
    public partial string CountsText { get; set; } = string.Empty;

    /// <summary>"Transfers to 3 accounts that are not selected: they will be omitted"; null when there are none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string? Note { get; set; }

    /// <summary>The accounts of the note with the numbers of the transfers: "Cash (2), Rent (1)".</summary>
    [ObservableProperty]
    public partial string? NoteDetails { get; set; }

    /// <summary>Why the transactions of the account cannot be imported; null when nothing is wrong.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string? Problem { get; set; }

    public bool HasNote    => Note is not null;
    public bool HasProblem => Problem is not null;

    partial void OnIsSelectedChanged(bool value) => Changed?.Invoke();

    partial void OnSelectedChoiceChanged(AccountChoiceItem value) => Changed?.Invoke();

    /// <summary>Takes the numbers and the notes of the plan; the selection and the choice stay as the user has set them.</summary>
    internal void Apply(DebitAndCreditAccountPlan plan)
    {
        CountsText = $"{Plural(plan.TransactionCount, "transaction")} in the range · {plan.AlreadyImportedCount} already imported";
        Problem    = plan.Problem;

        if (plan.UnselectedTransfers.Count == 0)
        {
            Note        = null;
            NoteDetails = null;
            return;
        }

        var count = plan.UnselectedTransfers.Count;
        Note = $"Transfers to {count} {(count == 1 ? "account that is" : "accounts that are")} not selected: they will be omitted";
        NoteDetails = string.Join(", ", plan.UnselectedTransfers.Select(n => $"{n.OtherAccount.Name} ({n.Count})"));
    }

    internal static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";
}
