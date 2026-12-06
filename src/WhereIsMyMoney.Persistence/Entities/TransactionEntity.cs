namespace WhereIsMyMoney.Persistence.Entities;

public class TransactionEntity
{
    public const int DescriptionMaxLength = 256;
    public const int NoteMaxLength        = 512;

    public Guid           Id                     { get; set; }
    public Guid           AccountId              { get; set; }
    public string         Type                   { get; set; } = string.Empty;
    public decimal        Amount                 { get; set; }
    public decimal        ConvertedAmount        { get; set; }
    public string         CurrencyCode           { get; set; } = string.Empty;
    public string         AccountCurrencyCode    { get; set; } = string.Empty;
    public decimal        ExchangeRate           { get; set; } = 1m;
    public string?        Description            { get; set; }
    public string?        Note                   { get; set; }
    public DateTimeOffset TransactionDate        { get; set; }
    public long           TransactionDateTicks   { get; set; }
    public Guid?          LinkedTransactionId    { get; set; }
    public Guid?          CategoryId             { get; set; }
    public Guid?          CounterpartyId         { get; set; }
    public string?        Color                  { get; set; }
    public bool           IsDebit                { get; set; }
    public bool           IsEdited               { get; set; }
    public bool           IsScheduled            { get; set; }
    public bool           ApplyAtTransactionDate { get; set; }
    public DateTimeOffset CreatedAt              { get; set; }
    public DateTimeOffset UpdatedAt              { get; set; }
    public bool           IsImported             { get; set; }
    public DateTimeOffset? ImportedAt            { get; set; }

    /// <summary>The application the transaction was imported from (<see cref="ExternalSources"/>); written once, when it is stored.</summary>
    public string?        ExternalSource         { get; set; }
    /// <summary>The id of the transaction in <see cref="ExternalSource"/>; written once, when it is stored.</summary>
    public string?        ExternalId             { get; set; }

    public AccountEntity   Account  { get; set; } = null!;
    public CurrencyEntity  Currency { get; set; } = null!;
    public CategoryEntity?     Category     { get; set; }
    public CounterpartyEntity? Counterparty { get; set; }

    public List<TransactionTagEntity> TransactionTags { get; set; } = [];
}
