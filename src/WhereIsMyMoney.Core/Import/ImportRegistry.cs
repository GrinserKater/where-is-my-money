using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Import;

/// <summary>The id of an object that was found or is going to be created, or the reason why it cannot be used (then <see cref="Id"/> is null).</summary>
public readonly record struct Resolution(Guid? Id, string? Error);

/// <summary>
/// The categories, counterparties and tags that exist and the ones that an import creates for its transactions, shared by
/// the imports. A transaction is planned in a <see cref="Scope"/>: what the scope creates is only kept aside until
/// <see cref="Scope.Commit"/>, which the import calls for a correct transaction only. Then the next transactions find it and
/// do not create it again. Names are compared ignoring the case, and an archived object is never used (it is an error).
/// </summary>
public sealed class ImportRegistry(
    IEnumerable<Category> categories, IEnumerable<Counterparty> counterparties, IEnumerable<Tag> tags)
{
    private readonly List<Category>     _categories     = [.. categories];
    private readonly List<Counterparty> _counterparties = [.. counterparties];
    private readonly List<Tag>          _tags           = [.. tags];

    private readonly List<Category>     _newCategories     = [];
    private readonly List<string>       _newCategoryPaths  = [];
    private readonly List<Counterparty> _newCounterparties = [];
    private readonly List<Tag>          _newTags           = [];

    /// <summary>The categories to create, a parent before its subcategories.</summary>
    public IReadOnlyList<Category> NewCategories => _newCategories;

    /// <summary>The same categories as "Parent > Child" (or just "Name" for a main category), in the same order.</summary>
    public IReadOnlyList<string> NewCategoryPaths => _newCategoryPaths;

    public IReadOnlyList<Counterparty> NewCounterparties => _newCounterparties;
    public IReadOnlyList<Tag>          NewTags           => _newTags;

    /// <summary>Starts planning one transaction.</summary>
    public Scope BeginScope() => new(this);

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public sealed class Scope(ImportRegistry registry)
    {
        private readonly List<Category>     _newCategories     = [];
        private readonly List<string>       _newCategoryPaths  = [];
        private readonly List<Counterparty> _newCounterparties = [];
        private readonly List<Tag>          _newTags           = [];

        /// <summary>
        /// The category with that path (its names from the main category down): an existing one, a new one, or an error.
        /// <paramref name="written"/> is how the path is written in the source; it names the category in the error.
        /// </summary>
        public Resolution ResolveCategory(IReadOnlyList<string> path, string written)
        {
            Guid?   id         = null;
            string? parentName = null;
            foreach (var name in path)
            {
                var pool = registry._categories
                    .Where(c => c.ParentId == id && SameName(c.Name, name))
                    .ToList();

                Category category;
                if (pool.FirstOrDefault(c => !c.IsArchived) is { } existing)
                {
                    category = existing;
                }
                else if (pool.Count > 0)
                {
                    return new Resolution(null, $"A category named \"{written}\" is archived: restore \"{name}\" in Categories first.");
                }
                else
                {
                    category = new Category { Id = Guid.CreateVersion7(), Name = name, ParentId = id };
                    _newCategories.Add(category);
                    _newCategoryPaths.Add(parentName is null ? name : $"{parentName} > {name}");
                }

                id         = category.Id;
                parentName = category.Name;
            }
            return new Resolution(id, null);
        }

        /// <summary>The counterparty of that kind and name (a payer or a payee): an existing one, a new one, or an error.</summary>
        public Resolution ResolveCounterparty(string name, CounterpartyKind kind)
        {
            var found = registry._counterparties
                .Where(c => c.Kind == kind && SameName(c.Name, name))
                .ToList();

            if (found.FirstOrDefault(c => !c.IsArchived) is { } existing) return new Resolution(existing.Id, null);
            if (found.Count > 0)
            {
                var noun = kind == CounterpartyKind.Payer ? "payer" : "payee";
                return new Resolution(null, $"A {noun} named \"{name}\" is archived: restore it in Counterparties first.");
            }

            var created = new Counterparty { Id = Guid.CreateVersion7(), Name = name, Kind = kind };
            _newCounterparties.Add(created);
            return new Resolution(created.Id, null);
        }

        /// <summary>The tag with that name: an existing one, a new one, or an error.</summary>
        public Resolution ResolveTag(string name)
        {
            var found = registry._tags.Where(t => SameName(t.Name, name)).ToList();

            if (found.FirstOrDefault(t => !t.IsArchived) is { } existing) return new Resolution(existing.Id, null);
            if (found.Count > 0)
                return new Resolution(null, $"A tag named \"{name}\" is archived: restore it in Tags first.");

            var created = new Tag { Id = Guid.CreateVersion7(), Name = name };
            _newTags.Add(created);
            return new Resolution(created.Id, null);
        }

        /// <summary>Keeps what this scope has to create, so that the next transactions find it. Called for a correct transaction only.</summary>
        public void Commit()
        {
            registry._categories.AddRange(_newCategories);
            registry._newCategories.AddRange(_newCategories);
            registry._newCategoryPaths.AddRange(_newCategoryPaths);
            registry._counterparties.AddRange(_newCounterparties);
            registry._newCounterparties.AddRange(_newCounterparties);
            registry._tags.AddRange(_newTags);
            registry._newTags.AddRange(_newTags);
        }
    }
}
