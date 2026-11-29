using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

public class AccountGroupConfiguration : IEntityTypeConfiguration<AccountGroupEntity>
{
    public void Configure(EntityTypeBuilder<AccountGroupEntity> builder)
    {
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Name).HasMaxLength(AccountGroupEntity.MaxNameLength).IsRequired();
        builder.HasMany(g => g.Accounts)
               .WithOne(a => a.Group)
               .HasForeignKey(a => a.GroupId)
               .OnDelete(DeleteBehavior.SetNull);
    }
}
