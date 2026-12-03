using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

public class TransactionConfiguration : IEntityTypeConfiguration<TransactionEntity>
{
    public void Configure(EntityTypeBuilder<TransactionEntity> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Type).HasMaxLength(32).IsRequired();
        builder.ToTable(t => t.HasCheckConstraint("CK_Transactions_Type",
            "Type IN ('Income', 'Expense', 'Transfer', 'BalanceAdjustment')"));
        builder.Property(t => t.Amount).HasColumnType("TEXT");
        builder.Property(t => t.ConvertedAmount).HasColumnType("TEXT");
        builder.Property(t => t.ExchangeRate).HasColumnType("TEXT");
        builder.Property(t => t.AccountCurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(TransactionEntity.DescriptionMaxLength);
        builder.Property(t => t.Note).HasMaxLength(TransactionEntity.NoteMaxLength);
        builder.Property(t => t.Color).HasMaxLength(7);
        builder.ConfigureExternalId();
        builder.HasOne(t => t.Account)
               .WithMany()
               .HasForeignKey(t => t.AccountId)
               .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(t => t.Currency)
               .WithMany()
               .HasForeignKey(t => t.CurrencyCode)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(t => t.Category)
               .WithMany()
               .HasForeignKey(t => t.CategoryId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(t => t.Counterparty)
               .WithMany()
               .HasForeignKey(t => t.CounterpartyId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
