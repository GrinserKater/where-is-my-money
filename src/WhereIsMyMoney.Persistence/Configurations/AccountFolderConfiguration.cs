using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

public class AccountFolderConfiguration : IEntityTypeConfiguration<AccountFolderEntity>
{
    public void Configure(EntityTypeBuilder<AccountFolderEntity> builder)
    {
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Name).HasMaxLength(100).IsRequired();
        builder.HasMany(f => f.Accounts)
               .WithOne(a => a.Folder)
               .HasForeignKey(a => a.FolderId)
               .OnDelete(DeleteBehavior.SetNull);
    }
}
