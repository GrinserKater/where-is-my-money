using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public class TransactionRowViewModel : ViewModelBase
{
    public string DateDisplay    { get; }
    public string Description    { get; }
    public string AmountDisplay  { get; }
    public string AmountColor    { get; }
    public string TypeLabel      { get; }
    public string TypeColor      { get; }
    public string TypeBackground { get; }

    public TransactionRowViewModel(Transaction tx, string accountCurrencyCode)
    {
        DateDisplay    = tx.TransactionDate.LocalDateTime.ToString("dd MMM yyyy");
        Description    = string.IsNullOrWhiteSpace(tx.Description) ? LabelFor(tx.Type) : tx.Description;
        AmountDisplay  = $"{(tx.IsDebit ? "-" : "+")}{tx.ConvertedAmount:N2} {accountCurrencyCode}";
        AmountColor    = tx.IsDebit ? "#EF5350" : "#4CAF50";
        TypeLabel      = LabelFor(tx.Type);
        TypeColor      = ColorFor(tx.Type);
        TypeBackground = ColorFor(tx.Type) + "22";
    }

    private static string LabelFor(TransactionType type) => type switch
    {
        TransactionType.Income            => "INC",
        TransactionType.Expense           => "EXP",
        TransactionType.Transfer          => "TRF",
        TransactionType.BalanceAdjustment => "ADJ",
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
