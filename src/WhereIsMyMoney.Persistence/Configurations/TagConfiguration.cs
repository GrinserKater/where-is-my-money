using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

public class TagConfiguration : IEntityTypeConfiguration<TagEntity>
{
    public void Configure(EntityTypeBuilder<TagEntity> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Name).HasMaxLength(TagEntity.MaxNameLength).IsRequired();
        builder.Property(t => t.IsArchived).HasDefaultValue(false);
    }
}
