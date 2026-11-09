using System.Windows.Input;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public class TransactionRowViewModel : ViewModelBase
{
    public Guid        Id                  { get; }
    public Transaction OriginalTransaction { get; }
    public string DateDisplay    { get; }
    public string Description    { get; }
    public string AmountDisplay  { get; }
    public string AmountColor    { get; }
    public string TypeLabel      { get; }
    public string TypeColor      { get; }
    public string TypeBackground { get; }

    public bool      IsEdited      { get; }
    public ICommand? EditCommand   { get; set; }
    public ICommand? DeleteCommand { get; set; }

    public TransactionRowViewModel(Transaction tx, string accountCurrencyCode)
    {
        Id                  = tx.Id;
        OriginalTransaction = tx;
        IsEdited       = tx.IsEdited;
        DateDisplay    = tx.TransactionDate.LocalDateTime.ToString("dd.MM.yyyy");
        Description    = tx.Description ?? string.Empty;
        AmountDisplay  = $"{(tx.IsDebit ? "-" : "+")}{tx.ConvertedAmount:N2} {accountCurrencyCode}";
        AmountColor    = tx.IsDebit ? "#EF5350" : "#4CAF50";
        TypeLabel      = LabelFor(tx.Type);
        TypeColor      = ColorFor(tx.Type);
        TypeBackground = tx.IsDebit ? ChipBackgroundDebit : ChipBackgroundCredit;
    }

    private const string ChipBackgroundDebit  = "#4CAF5022";
    private const string ChipBackgroundCredit = "#EF535022";

    private static string LabelFor(TransactionType type) => type switch
    {
        TransactionType.Income            => "INC",
        TransactionType.Expense           => "EXP",
        TransactionType.Transfer          => "TRF",
        TransactionType.BalanceAdjustment => "BAL",
        _                                 => "???",
    };

    private static string ColorFor(TransactionType type) => type switch
    {
        TransactionType.Income            => "#4CAF50",
        TransactionType.Expense           => "#EF5350",
        TransactionType.Transfer          => "#7C6AF7",
        TransactionType.BalanceAdjustment => "#FF9800",
        _                                 => "#5A5A6E",
    };
}
