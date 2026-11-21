namespace WhereIsMyMoney.Persistence.Entities;

/// <summary>Link between a transaction and one of its tags.</summary>
public class TransactionTagEntity
{
    public Guid TransactionId { get; set; }
    public Guid TagId         { get; set; }

    public TransactionEntity Transaction { get; set; } = null!;
    public TagEntity         Tag         { get; set; } = null!;
}
