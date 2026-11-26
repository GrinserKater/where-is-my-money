using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

public class CounterpartyConfiguration : IEntityTypeConfiguration<CounterpartyEntity>
{
    public void Configure(EntityTypeBuilder<CounterpartyEntity> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Name).HasMaxLength(CounterpartyEntity.MaxNameLength).IsRequired();
        builder.Property(c => c.Kind).HasMaxLength(16).IsRequired();
        builder.Property(c => c.IsArchived).HasDefaultValue(false);
        builder.ToTable(t => t.HasCheckConstraint("CK_Counterparties_Kind", "Kind IN ('Payee', 'Payer')"));
    }
}
