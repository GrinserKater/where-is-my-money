using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Configurations;

internal static class ExternalIdConfiguration
{
    private const string SourceProperty = "ExternalSource";
    private const string IdProperty     = "ExternalId";

    /// <summary>
    /// The external id (a source and the id in it) of an entity that has the properties <c>ExternalSource</c> and
    /// <c>ExternalId</c>: optional, at most one object per (source, id), and written once. An update of the object (an edit,
    /// hiding, sorting) never touches it, so that an object that was edited after the import is still recognised by the next
    /// one. SQLite treats the empty values as different, so any number of objects may have none.
    /// </summary>
    public static void ConfigureExternalId<T>(this EntityTypeBuilder<T> builder) where T : class
    {
        builder.Property<string?>(SourceProperty).HasMaxLength(ExternalSources.MaxSourceLength);
        builder.Property<string?>(IdProperty).HasMaxLength(ExternalSources.MaxIdLength);
        builder.Property<string?>(SourceProperty).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property<string?>(IdProperty).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.HasIndex(SourceProperty, IdProperty).IsUnique();
    }
}
