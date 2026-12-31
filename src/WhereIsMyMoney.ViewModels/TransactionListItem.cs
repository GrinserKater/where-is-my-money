using System.Globalization;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>A row of the list of the transactions of an account: what the user reads of one transaction.</summary>
public sealed class TransactionListItem
{
    private const string IncomeColor     = "#4CAF50";
    private const string ExpenseColor    = "#EF5350";
    private const string TransferColor   = "#7C6AF7";
    private const string AdjustmentColor = "#FF9800";
    private const string OtherColor      = "#5A5A6E";

    /// <param name="transaction">The transaction.</param>
    /// <param name="accountCurrencyCode">The currency of the account: the amount of a row is shown in it.</param>
    /// <param name="categoryPath">The category as shown on a row ("Parent › Child"); null when it has none.</param>
    /// <param name="counterpartyName">The name of the counterparty; null when it has none.</param>
    /// <param name="transferAccountName">For a leg of a transfer: the account on the other side.</param>
    public TransactionListItem(
        Transaction transaction, string accountCurrencyCode, string? categoryPath = null, string? counterpartyName = null,
        string? transferAccountName = null)
    {
        Transaction = transaction;

        var text = TransactionRowText.For(transaction, categoryPath, counterpartyName);
        MainLead   = text.MainLead;
        MainTrail  = text.MainTrail;
        DetailLine = text.DetailLine;

        TransferText = transaction.Type == TransactionType.Transfer && !string.IsNullOrWhiteSpace(transferAccountName)
            ? $"{(transaction.IsDebit ? "→" : "←")} {transferAccountName}"
            : null;

        DateDisplay   = transaction.TransactionDate.LocalDateTime.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        AmountDisplay = $"{(transaction.IsDebit ? "-" : "+")}{transaction.ConvertedAmount.ToString("N2", CultureInfo.CurrentCulture)} {accountCurrencyCode}";
        AmountColor   = transaction.IsDebit ? ExpenseColor : IncomeColor;
        TypeLabel     = LabelFor(transaction.Type);
        TypeColor     = ColorFor(transaction.Type);
        TypeBackground = "#22" + TypeColor[1..];   // the colour of the type, faint (Avalonia writes the alpha first: #AARRGGBB)
    }

    public Transaction Transaction { get; }

    public Guid Id => Transaction.Id;

    public string? MainLead   { get; }
    public string? MainTrail  { get; }
    public string? DetailLine { get; }

    public bool HasMainText   => MainLead is not null;
    public bool HasDetailLine => DetailLine is not null;

    /// <summary>For a leg of a transfer: where the money went ("→ name") or came from ("← name").</summary>
    public string? TransferText { get; }

    public bool HasTransferText => TransferText is not null;

    /// <summary>The day in the local time ("15.03.2026").</summary>
    public string DateDisplay { get; }

    /// <summary>The amount with its sign and the currency of the account ("-12.50 CHF").</summary>
    public string AmountDisplay { get; }

    public string AmountColor { get; }

    /// <summary>The short name of the type: INC, EXP, TRF, BAL.</summary>
    public string TypeLabel { get; }

    public string TypeColor { get; }

    public string TypeBackground { get; }

    /// <summary>The transaction was edited after it was made (the row shows a dot).</summary>
    public bool IsEdited => Transaction.IsEdited;

    /// <summary>The transaction came from an import (the row shows a small "i").</summary>
    public bool IsImported => Transaction.IsImported;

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
        TransactionType.Income            => IncomeColor,
        TransactionType.Expense           => ExpenseColor,
        TransactionType.Transfer          => TransferColor,
        TransactionType.BalanceAdjustment => AdjustmentColor,
        _                                 => OtherColor,
    };
}
