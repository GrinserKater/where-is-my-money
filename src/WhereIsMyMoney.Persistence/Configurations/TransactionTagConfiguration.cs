using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

public class TransactionTagConfiguration : IEntityTypeConfiguration<TransactionTagEntity>
{
    public void Configure(EntityTypeBuilder<TransactionTagEntity> builder)
    {
        builder.HasKey(l => new { l.TransactionId, l.TagId });
        builder.HasOne(l => l.Transaction)
               .WithMany(t => t.TransactionTags)
               .HasForeignKey(l => l.TransactionId)
               .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(l => l.Tag)
               .WithMany()
               .HasForeignKey(l => l.TagId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
