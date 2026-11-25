using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Import;

/// <summary>
/// Turns the rows of an import file into a plan: checks every rule that depends on the account, the currencies and
/// the data that already exist, and works out which categories, counterparties and tags have to be created.
/// Everything is reported (not only the first problem), and a row that has a problem creates nothing.
/// </summary>
public static class TransactionImportPlanner
{
    public static ImportPlan Plan(ParsedImportFile file, ImportContext context)
    {
        if (file.FileError is not null)
            return new ImportPlan { FileError = file.FileError };
        if (context.Account.IsArchived)
            return new ImportPlan { FileError = "The account is archived: transactions cannot be imported into it." };

        var registry     = new Registry(context);
        var transactions = new List<Transaction>();
        var errors       = new List<ImportIssue>();
        var warnings     = new List<ImportIssue>();
        var dates        = new List<DateTime>();
        int income = 0, expense = 0;

        foreach (var row in file.Rows)
        {
            var planner = new RowPlanner(row, context, registry);
            planner.Run();

            errors.AddRange(row.Errors);
            errors.AddRange(planner.Errors);
            warnings.AddRange(row.Warnings);

            if (planner.Transaction is not { } transaction) continue;
            planner.Commit();
            transactions.Add(transaction);
            dates.Add(row.Timestamp!.Value);
            if (transaction.Type == TransactionType.Income) income++; else expense++;
        }

        return new ImportPlan
        {
            Transactions      = transactions,
            NewCategories     = registry.NewCategories,
            NewCategoryPaths  = registry.NewCategoryPaths,
            NewCounterparties = registry.NewCounterparties,
            NewTags           = registry.NewTags,
            Errors            = errors,
            Warnings          = warnings,
            IncomeCount       = income,
            ExpenseCount      = expense,
            FirstDate         = dates.Count > 0 ? dates.Min() : null,
            LastDate          = dates.Count > 0 ? dates.Max() : null,
        };
    }

    /// <summary>The data that exist or are going to be created by the rows planned so far.</summary>
    private sealed class Registry(ImportContext context)
    {
        public List<Category>     Categories     { get; } = [.. context.Categories];
        public List<Counterparty> Counterparties { get; } = [.. context.Counterparties];
        public List<Tag>          Tags           { get; } = [.. context.Tags];

        public List<Category>     NewCategories     { get; } = [];
        public List<string>       NewCategoryPaths  { get; } = [];
        public List<Counterparty> NewCounterparties { get; } = [];
        public List<Tag>          NewTags           { get; } = [];
    }

    private enum Match { Found, ArchivedOnly, Missing }

    /// <summary>
    /// Plans one transaction. What it has to create is only kept aside until <see cref="Commit"/>, which is called
    /// for a correct row only.
    /// </summary>
    private sealed class RowPlanner(ImportRow row, ImportContext context, Registry registry)
    {
        private readonly List<ImportIssue>  _errors = [];
        private readonly List<Category>     _newCategories     = [];
        private readonly List<string>       _newCategoryPaths  = [];
        private readonly List<Counterparty> _newCounterparties = [];
        private readonly List<Tag>          _newTags           = [];

        public IReadOnlyList<ImportIssue> Errors => _errors;

        /// <summary>The planned transaction; null when the row has any problem.</summary>
        public Transaction? Transaction { get; private set; }

        public void Run()
        {
            var amount   = CheckTotal();
            var currency = CheckCurrencies();
            var rate     = CheckRatio(currency);
            var date     = CheckTimestamp();
            CheckLength("Description", row.Description, Models.Transaction.MaxDescriptionLength);
            CheckLength("Note", row.Note, Models.Transaction.MaxNoteLength);
            var color          = CheckColor();
            var categoryId     = ResolveCategory();
            var counterpartyId = ResolveCounterparty();
            var tagIds         = ResolveTags();

            if (row.Errors.Count > 0 || _errors.Count > 0) return;
            if (row.Type is not { } type || amount is not { } total || currency is null || rate is not { } exchangeRate
                || date is not { } moment)
                return;

            Transaction = new Transaction
            {
                Id                  = Guid.CreateVersion7(),
                AccountId           = context.Account.Id,
                Type                = type,
                Amount              = total,
                ConvertedAmount     = total * exchangeRate,
                Currency            = currency,
                AccountCurrencyCode = context.Account.Currency.Code,
                ExchangeRate        = exchangeRate,
                Description         = row.Description,
                Note                = row.Note,
                Color               = color,
                CategoryId          = categoryId,
                CounterpartyId      = counterpartyId,
                TagIds              = tagIds,
                IsDebit             = type == TransactionType.Expense,
                TransactionDate     = moment,
                IsImported          = true,
            };
        }

        /// <summary>Keeps what the row has to create, so that the next rows find it.</summary>
        public void Commit()
        {
            registry.Categories.AddRange(_newCategories);
            registry.NewCategories.AddRange(_newCategories);
            registry.NewCategoryPaths.AddRange(_newCategoryPaths);
            registry.Counterparties.AddRange(_newCounterparties);
            registry.NewCounterparties.AddRange(_newCounterparties);
            registry.Tags.AddRange(_newTags);
            registry.NewTags.AddRange(_newTags);
        }

        private void Error(string field, string message) => _errors.Add(new ImportIssue(row.Number, field, message));

        // ── Amounts, currencies and the date ─────────────────────────────────────────────

        private decimal? CheckTotal()
        {
            if (row.Total is not { } total) return null;

            var rounded = Math.Round(total, 2, MidpointRounding.AwayFromZero);
            if (rounded > 0) return rounded;
            Error("Total", "Total must be greater than 0 (it is rounded to 2 decimal places).");
            return null;
        }

        /// <summary>The currency of the transaction, taken from the list of the application.</summary>
        private Currency? CheckCurrencies()
        {
            Currency? currency = null;
            if (row.TransactionCurrency is { } code)
            {
                currency = context.Currencies.FirstOrDefault(c => SameName(c.Code, code));
                if (currency is null)
                    Error("TransactionCurrency", $"The currency \"{code}\" is not in the list of currencies of the application.");
            }

            if (row.AccountCurrency is { } accountCode && !SameName(accountCode, context.Account.Currency.Code))
                Error("AccountCurrency",
                    $"AccountCurrency \"{accountCode}\" is not the currency of the account ({context.Account.Currency.Code}).");

            return currency;
        }

        /// <summary>The exchange rate to store; null when it cannot be worked out.</summary>
        private decimal? CheckRatio(Currency? currency)
        {
            if (row.Ratio is <= 0)
            {
                Error("Ratio", "Ratio must be greater than 0.");
                return null;
            }
            if (currency is null) return null;

            if (SameName(currency.Code, context.Account.Currency.Code))
            {
                if (row.Ratio is { } given && given != 1m)
                {
                    Error("Ratio", "Ratio must be 1 (or left out) when the currency of the transaction is the currency of the account.");
                    return null;
                }
                return 1m;
            }

            if (row.Ratio is { } ratio) return ratio;
            Error("Ratio", "Ratio is required when the currency of the transaction is not the currency of the account.");
            return null;
        }

        private DateTimeOffset? CheckTimestamp()
        {
            if (row.Timestamp is not { } timestamp) return null;

            if (context.TimeZone.IsInvalidTime(timestamp))
            {
                Error("Timestamp", "This time does not exist in the time zone of this computer (the clocks are set forward then).");
                return null;
            }
            return TransactionTime.Compose(timestamp.Date, timestamp.Hour, timestamp.Minute, context.TimeZone);
        }

        // ── Texts ────────────────────────────────────────────────────────────────────────

        private void CheckLength(string field, string? text, int max)
        {
            if (text is not null && text.Length > max)
                Error(field, $"{field} can have at most {max} characters (it has {text.Length}).");
        }

        /// <summary>The colour as the palette spells it.</summary>
        private string? CheckColor()
        {
            if (row.Color is not { } text) return null;

            var color = ColorPalette.Colors.FirstOrDefault(c => SameName(c, text));
            if (color is null)
                Error("Color", $"Color must be one of the colours of the application: {string.Join(", ", ColorPalette.Colors)}.");
            return color;
        }

        // ── Category, counterparty and tags ──────────────────────────────────────────────

        private Guid? ResolveCategory()
        {
            if (row.Category is not { } text) return null;

            var parts = text.Split('>').Select(p => p.Trim()).ToList();
            if (parts.Count > 2)
            {
                Error("Category", "A category can have only two levels (\"Parent > Child\").");
                return null;
            }
            if (parts.Any(p => p.Length == 0))
            {
                Error("Category", "A part of the category is empty (use \"Parent > Child\").");
                return null;
            }
            var tooLong = false;
            foreach (var part in parts.Where(p => p.Length > Category.MaxNameLength))
            {
                Error("Category", $"A category name can have at most {Category.MaxNameLength} characters (\"{Shorten(part)}\" has {part.Length}).");
                tooLong = true;
            }
            if (tooLong) return null;

            var parent = ResolveCategoryPart(parts[0], parentId: null, parentName: null, text);
            if (parent is null || parts.Count == 1) return parent?.Id;

            var child = ResolveCategoryPart(parts[1], parent.Id, parent.Name, text);
            return child?.Id;
        }

        /// <summary>The category of that name under that parent: the existing one, a new one, or null with an error.</summary>
        private Category? ResolveCategoryPart(string name, Guid? parentId, string? parentName, string written)
        {
            var pool = registry.Categories
                .Where(c => c.ParentId == parentId && SameName(c.Name, name))
                .ToList();

            if (pool.FirstOrDefault(c => !c.IsArchived) is { } existing) return existing;
            if (pool.Count > 0)
            {
                Error("Category", $"A category named \"{written}\" is archived: restore \"{name}\" in Categories first.");
                return null;
            }

            var created = new Category { Id = Guid.CreateVersion7(), Name = name, ParentId = parentId };
            _newCategories.Add(created);
            _newCategoryPaths.Add(parentName is null ? name : $"{parentName} > {name}");
            return created;
        }

        private Guid? ResolveCounterparty()
        {
            if (row.Counterparty is not { } name) return null;

            if (name.Length > Counterparty.MaxNameLength)
            {
                Error("Counterparty", $"A counterparty name can have at most {Counterparty.MaxNameLength} characters (it has {name.Length}).");
                return null;
            }
            if (row.Type is not { } type) return null;

            var kind  = type == TransactionType.Income ? CounterpartyKind.Payer : CounterpartyKind.Payee;
            var noun  = type == TransactionType.Income ? "payer" : "payee";
            var found = registry.Counterparties
                .Where(c => c.Kind == kind && SameName(c.Name, name))
                .ToList();

            if (found.FirstOrDefault(c => !c.IsArchived) is { } existing) return existing.Id;
            if (found.Count > 0)
            {
                Error("Counterparty", $"A {noun} named \"{name}\" is archived: restore it in Counterparties first.");
                return null;
            }

            var created = new Counterparty { Id = Guid.CreateVersion7(), Name = name, Kind = kind };
            _newCounterparties.Add(created);
            return created.Id;
        }

        private IReadOnlyList<Guid> ResolveTags()
        {
            var ids  = new List<Guid>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ok   = true;

            foreach (var name in row.Tags)
            {
                if (name.Length > Tag.MaxNameLength)
                {
                    Error("Tags", $"A tag name can have at most {Tag.MaxNameLength} characters (\"{Shorten(name)}\" has {name.Length}).");
                    ok = false;
                    continue;
                }
                if (!seen.Add(name))
                {
                    Error("Tags", $"The tag \"{name}\" is given more than once.");
                    ok = false;
                    continue;
                }

                var found = registry.Tags.Where(t => SameName(t.Name, name)).ToList();
                if (found.FirstOrDefault(t => !t.IsArchived) is { } existing)
                {
                    ids.Add(existing.Id);
                    continue;
                }
                if (found.Count > 0)
                {
                    Error("Tags", $"A tag named \"{name}\" is archived: restore it in Tags first.");
                    ok = false;
                    continue;
                }

                var created = new Tag { Id = Guid.CreateVersion7(), Name = name };
                _newTags.Add(created);
                ids.Add(created.Id);
            }

            if (seen.Count > Models.Transaction.MaxTags)
            {
                Error("Tags", $"A transaction can have at most {Models.Transaction.MaxTags} tags.");
                ok = false;
            }
            return ok ? ids : [];
        }

        private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>A long text cut for a message.</summary>
        private static string Shorten(string text) => text.Length <= 30 ? text : text[..30] + "…";
    }
}
