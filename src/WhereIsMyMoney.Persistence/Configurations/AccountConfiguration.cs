using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

public class AccountConfiguration : IEntityTypeConfiguration<AccountEntity>
{
    public void Configure(EntityTypeBuilder<AccountEntity> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Name).HasMaxLength(AccountEntity.MaxNameLength).IsRequired();
        builder.Property(a => a.Icon).HasMaxLength(AccountEntity.MaxIconLength);
        builder.Property(a => a.Color).HasMaxLength(7);
        builder.ConfigureExternalId();
        builder.Property(a => a.InitialBalance).HasColumnType("TEXT");
        builder.HasOne(a => a.Currency)
               .WithMany()
               .HasForeignKey(a => a.CurrencyCode)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
