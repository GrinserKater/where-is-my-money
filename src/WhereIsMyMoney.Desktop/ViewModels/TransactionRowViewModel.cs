using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Search;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class TransactionRowViewModel : ViewModelBase
{
    public Guid        Id                  { get; }
    public Transaction OriginalTransaction { get; }
    /// <summary>How much of the transaction's colour is mixed into the row background.</summary>
    public const double RowTintStrength = 0.12;

    public const string DefaultRowBackground = "#1A1A24";

    /// <summary>The row background: the default one, or the transaction's colour mixed into it.</summary>
    public string RowBackground  { get; }

    public string DateDisplay    { get; }
    public string Description    { get; }

    /// <summary>What the row shows as text (see <see cref="TransactionRowContent"/>).</summary>
    public string? MainLead      { get; }
    public string? MainTrail     { get; }
    public string? DetailLine    { get; }
    public bool    HasMainText   { get; }
    public bool    HasDetailLine { get; }
    public string AmountDisplay  { get; }
    public string AmountColor    { get; }
    public string TypeLabel      { get; }
    public string TypeColor      { get; }
    public string TypeBackground { get; }

    public bool      IsEdited      { get; }

    /// <summary>True for a transaction that came from an import (the row shows a small "i").</summary>
    public bool      IsImported    { get; }

    /// <summary>The tooltip of the "i": when the transaction was imported, in local time.</summary>
    public string?   ImportedTooltip { get; }

    /// <summary>True for a leg of a transfer between two accounts.</summary>
    public bool IsTransfer { get; }

    /// <summary>For a transfer leg: where the money went ("→ name") or came from ("← name").</summary>
    public string? TransferText { get; }

    public bool HasTransferText => TransferText is not null;

    /// <summary>For a transfer leg: the account on the other side.</summary>
    public string? CounterpartAccountName { get; }

    /// <summary>
    /// The account of the transaction, for a list that holds the transactions of several accounts (the list of an account does not say it:
    /// null there).
    /// </summary>
    public string? AccountName { get; }

    public bool HasAccountName => !string.IsNullOrWhiteSpace(AccountName);

    public ICommand? EditCommand   { get; set; }
    public ICommand? DeleteCommand { get; set; }

    /// <summary>What the search looks at in this transaction.</summary>
    public TransactionSearchData SearchData { get; }

    // The texts of the row as pieces, with what the user searched for marked (see ApplyHighlight).
    [ObservableProperty] public partial IReadOnlyList<TextPart> MainParts     { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TextPart> DetailParts   { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TextPart> TransferParts { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TextPart> AmountParts   { get; set; } = [];

    /// <summary>Marks the words of the search in the texts of the row, and the amount when a number or a range matched it.</summary>
    public void ApplyHighlight(SearchQuery query, bool amountMatches)
    {
        var words = query.HighlightWords;

        MainParts     = [.. TextHighlighter.Split(MainLead ?? string.Empty, words),
                         .. TextHighlighter.Split(MainTrail ?? string.Empty, words, dimmed: true)];
        DetailParts   = TextHighlighter.Split(DetailLine ?? string.Empty, words);
        TransferParts = TextHighlighter.Split(TransferText ?? string.Empty, words);
        AmountParts   = [new TextPart(AmountDisplay, IsMatch: amountMatches)];
    }

    public TransactionRowViewModel(
        Transaction tx, string accountCurrencyCode, string? counterpartAccountName = null,
        string? categoryPath = null, string? counterpartyName = null, IReadOnlyList<string>? tagNames = null, string? accountName = null)
    {
        Id                  = tx.Id;
        AccountName         = accountName;
        OriginalTransaction = tx;
        IsEdited       = tx.IsEdited;
        IsImported     = tx.IsImported;
        ImportedTooltip = !tx.IsImported ? null
            : tx.ImportedAt is { } importedAt
                ? $"Imported on {importedAt.LocalDateTime.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)}"
                : "Imported";
        RowBackground  = ColorTint.Blend(DefaultRowBackground, tx.Color, RowTintStrength);
        IsTransfer     = tx.Type == TransactionType.Transfer;
        CounterpartAccountName = IsTransfer ? counterpartAccountName : null;
        TransferText   = IsTransfer && !string.IsNullOrWhiteSpace(counterpartAccountName)
            ? $"{(tx.IsDebit ? "→" : "←")} {counterpartAccountName}"
            : null;
        DateDisplay    = tx.TransactionDate.LocalDateTime.ToString("dd.MM.yyyy");
        Description    = tx.Description ?? string.Empty;

        var content    = TransactionRowContent.For(tx, categoryPath, counterpartyName);
        MainLead       = content.MainLead;
        MainTrail      = content.MainTrail;
        DetailLine     = content.DetailLine;
        HasMainText    = content.HasMainText;
        HasDetailLine  = content.HasDetailLine;
        AmountDisplay  = $"{(tx.IsDebit ? "-" : "+")}{tx.ConvertedAmount:N2} {accountCurrencyCode}";
        AmountColor    = tx.IsDebit ? "#EF5350" : "#4CAF50";
        TypeLabel      = LabelFor(tx.Type);
        TypeColor      = ColorFor(tx.Type);
        TypeBackground = tx.IsDebit ? ChipBackgroundDebit : ChipBackgroundCredit;

        SearchData = new TransactionSearchData(
            new[] { tx.Description, tx.Note, categoryPath, counterpartyName, counterpartAccountName }
                .Concat(tagNames ?? [])
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t!)
                .ToList(),
            new[] { Math.Abs(tx.ConvertedAmount), Math.Abs(tx.Amount) }.Distinct().ToList());

        ApplyHighlight(SearchQuery.Empty, amountMatches: false);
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
