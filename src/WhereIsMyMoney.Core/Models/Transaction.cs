using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Models;

public record Transaction
{
    public const int MaxTags              = 5;
    public const int MaxDescriptionLength = TransactionEntity.DescriptionMaxLength;
    public const int MaxNoteLength        = TransactionEntity.NoteMaxLength;

    public static readonly Transaction Empty = new();

    public Guid            Id                     { get; init; }
    public Guid            AccountId              { get; init; }
    public TransactionType Type                   { get; init; }
    public decimal         Amount                 { get; init; }
    public decimal         ConvertedAmount        { get; init; }
    public Currency        Currency               { get; init; } = Currency.Empty;
    public string          AccountCurrencyCode    { get; init; } = string.Empty;
    public decimal         ExchangeRate           { get; init; } = 1m;
    public string?         Description            { get; init; }
    public string?         Note                   { get; init; }
    public DateTimeOffset  TransactionDate        { get; init; }
    public Guid?           LinkedTransactionId    { get; init; }
    public Guid?           CategoryId             { get; init; }
    public Category?       Category               { get; init; }
    public Guid?           CounterpartyId         { get; init; }
    public IReadOnlyList<Guid> TagIds             { get; init; } = [];
    public string?         Color                  { get; init; }
    public bool            IsDebit                { get; init; }
    public bool            IsEdited               { get; init; }
    public bool            IsScheduled            { get; init; }
    public bool            ApplyAtTransactionDate { get; init; }
    public DateTimeOffset  CreatedAt              { get; init; }
    public DateTimeOffset  UpdatedAt              { get; init; }
    /// <summary>Internal: set only by the import; never edited by the user.</summary>
    public bool            IsImported             { get; init; }
    public DateTimeOffset? ImportedAt             { get; init; }
    /// <summary>The application the transaction was imported from, and its id there; set only by an import, never edited.</summary>
    public string?         ExternalSource         { get; init; }
    public string?         ExternalId             { get; init; }
}
