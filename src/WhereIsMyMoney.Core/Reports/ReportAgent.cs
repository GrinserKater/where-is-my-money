using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Reports;

public class ReportAgent(
    TransactionRepository transactions, CategoryRepository categories, CounterpartyRepository counterparties, TimeProvider time) : IReportAgent
{
    private const string PathSeparator = " → ";

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCategoryAsync(ReportFilter filter, bool groupSubcategories)
        => FetchByCategoryAsync(filter, TransactionType.Expense, groupSubcategories);

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(ReportFilter filter, bool groupSubcategories)
        => FetchByCategoryAsync(filter, TransactionType.Income, groupSubcategories);

    /// <summary>The report by category of the transactions of one type.</summary>
    private async Task<Result<IReadOnlyList<CurrencyFacet>>> FetchByCategoryAsync(ReportFilter filter, TransactionType type, bool groupSubcategories)
    {
        var (from, to) = UtcTicksOf(filter.Period);
        var sums = await transactions.FetchSumsByCategoryAsync(type.ToString(), from, to, CategoriesOf(filter), AccountsOf(filter), TagsOf(filter), CurrenciesOf(filter));
        if (!sums.IsSuccess)
            return Result<IReadOnlyList<CurrencyFacet>>.Failure(sums.Error!);

        var all = await categories.FetchAllAsync();
        if (!all.IsSuccess)
            return Result<IReadOnlyList<CurrencyFacet>>.Failure(all.Error!);

        var byId = all.Value!.Select(c => c.ToModel()).ToDictionary(c => c.Id);

        return Result<IReadOnlyList<CurrencyFacet>>.Success(Rank(sums.Value!
            .GroupBy(s => s.CurrencyCode)
            .Select(currency => BuildCurrency(
                currency.Key,
                currency.Select(s => (RowKey(s.CategoryId, byId, groupSubcategories), s.Total)),
                id => groupSubcategories ? byId[id].Name : PathOf(id, byId),
                FacetRow.NoCategoryName))));
    }

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCounterpartyAsync(ReportFilter filter)
        => FetchByCounterpartyAsync(filter, TransactionType.Expense, FacetRow.NoPayeeName);

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCounterpartyAsync(ReportFilter filter)
        => FetchByCounterpartyAsync(filter, TransactionType.Income, FacetRow.NoPayerName);

    /// <summary>The report by counterparty of the transactions of one type; <paramref name="noName"/> is the name of the row without a counterparty.</summary>
    private async Task<Result<IReadOnlyList<CurrencyFacet>>> FetchByCounterpartyAsync(ReportFilter filter, TransactionType type, string noName)
    {
        var (from, to) = UtcTicksOf(filter.Period);
        var sums = await transactions.FetchSumsByCounterpartyAsync(type.ToString(), from, to, CategoriesOf(filter), AccountsOf(filter), TagsOf(filter), CurrenciesOf(filter));
        if (!sums.IsSuccess)
            return Result<IReadOnlyList<CurrencyFacet>>.Failure(sums.Error!);

        var all = await counterparties.FetchAllAsync();
        if (!all.IsSuccess)
            return Result<IReadOnlyList<CurrencyFacet>>.Failure(all.Error!);

        var names = all.Value!.ToDictionary(c => c.Id, c => c.Name);

        return Result<IReadOnlyList<CurrencyFacet>>.Success(Rank(sums.Value!
            .GroupBy(s => s.CurrencyCode)
            .Select(currency => BuildCurrency(
                currency.Key,
                currency.Select(s => (s.CounterpartyId is { } id && names.ContainsKey(id) ? id : (Guid?)null, s.Total)),
                id => names[id],
                noName))));
    }

    public async Task<Result<DaySpan?>> FetchTransactionDaysAsync(TransactionType type, ReportFilter filter)
    {
        var range = await transactions.FetchDateRangeAsync(type.ToString(), CategoriesOf(filter), AccountsOf(filter), TagsOf(filter), CurrenciesOf(filter));
        if (!range.IsSuccess)
            return Result<DaySpan?>.Failure(range.Error!);

        if (range.Value is not { } dates)
            return Result<DaySpan?>.Success(null);

        var zone = time.LocalTimeZone;
        return Result<DaySpan?>.Success(new DaySpan(LocalDayOf(dates.FirstTicks, zone), LocalDayOf(dates.LastTicks, zone)));
    }

    public async Task<Result<ReportRowTransactions>> FetchCategoryRowTransactionsAsync(
        ReportFilter filter, TransactionType type, string currencyCode, Guid? categoryId, bool groupSubcategories, int skip, int take)
    {
        if (InvalidPage(skip, take) is { } invalid)
            return Result<ReportRowTransactions>.Failure(invalid);

        TransactionCategoryFilter row;
        if (categoryId is not { } id)
            row = new TransactionCategoryFilter([], IncludeNone: true);
        else if (!groupSubcategories)
            row = new TransactionCategoryFilter([id], IncludeNone: false);
        else
        {
            var all = await categories.FetchAllAsync();
            if (!all.IsSuccess)
                return Result<ReportRowTransactions>.Failure(all.Error!);

            var ids = DescendantsOf(id, all.Value!.Select(c => c.ToModel()).ToList());
            if (ids.Count == 0)   // a category that does not exist has no transactions (and nothing chosen would let all of them through)
                return Result<ReportRowTransactions>.Success(new ReportRowTransactions([], 0, 0m));
            row = new TransactionCategoryFilter(ids, IncludeNone: false);
        }

        var (from, to) = UtcTicksOf(filter.Period);
        var page = await transactions.FetchByCategoryRowAsync(
            type.ToString(), currencyCode, row, skip, take, from, to, CategoriesOf(filter), AccountsOf(filter), TagsOf(filter), CurrenciesOf(filter));
        return RowOf(page);
    }

    public async Task<Result<ReportRowTransactions>> FetchCounterpartyRowTransactionsAsync(
        ReportFilter filter, TransactionType type, string currencyCode, Guid? counterpartyId, int skip, int take)
    {
        if (InvalidPage(skip, take) is { } invalid)
            return Result<ReportRowTransactions>.Failure(invalid);

        var (from, to) = UtcTicksOf(filter.Period);
        var page = await transactions.FetchByCounterpartyRowAsync(
            type.ToString(), currencyCode, counterpartyId, skip, take, from, to, CategoriesOf(filter), AccountsOf(filter), TagsOf(filter), CurrenciesOf(filter));
        return RowOf(page);
    }

    private static Exception? InvalidPage(int skip, int take) =>
        skip < 0 ? new ArgumentOutOfRangeException(nameof(skip), "The number of transactions to skip cannot be negative.")
        : take <= 0 ? new ArgumentOutOfRangeException(nameof(take), "The number of transactions to take must be positive.")
        : null;

    private static Result<ReportRowTransactions> RowOf(Result<TransactionsOfRow> page) => page.IsSuccess
        ? Result<ReportRowTransactions>.Success(new ReportRowTransactions(page.Value!.Items.Select(e => e.ToModel()).ToList(), page.Value.Count, page.Value.Total))
        : Result<ReportRowTransactions>.Failure(page.Error!);

    /// <summary>The category and all that are below it (its subcategories, theirs, and so on); empty when there is no such category. A loop of parents (that the application never makes) ends the walk.</summary>
    private static List<Guid> DescendantsOf(Guid id, IReadOnlyList<Category> all)
    {
        if (all.All(c => c.Id != id))
            return [];

        var children = all.Where(c => c.ParentId.HasValue).ToLookup(c => c.ParentId!.Value, c => c.Id);
        var found    = new List<Guid> { id };
        var seen     = new HashSet<Guid> { id };
        for (var i = 0; i < found.Count; i++)
        {
            foreach (var child in children[found[i]])
            {
                if (seen.Add(child))
                    found.Add(child);
            }
        }
        return found;
    }

    /// <summary>The categories of the filter as the repository takes them; nothing chosen is no filter.</summary>
    private static TransactionCategoryFilter? CategoriesOf(ReportFilter filter) =>
        filter.Categories.IsEmpty ? null : new TransactionCategoryFilter(filter.Categories.Ids, filter.Categories.IncludeNone);

    /// <summary>The accounts of the filter as the repository takes them; nothing chosen is no filter.</summary>
    private static IReadOnlyCollection<Guid>? AccountsOf(ReportFilter filter) =>
        filter.Accounts.IsEmpty ? null : filter.Accounts.Ids;

    public async Task<Result<IReadOnlyList<BalanceFacet>>> FetchDrainVsGainAsync(ReportFilter filter)
    {
        var drain = await FetchDrainByCategoryAsync(filter, groupSubcategories: false);
        if (!drain.IsSuccess)
            return Result<IReadOnlyList<BalanceFacet>>.Failure(drain.Error!);

        var gain = await FetchGainByCategoryAsync(filter, groupSubcategories: false);
        if (!gain.IsSuccess)
            return Result<IReadOnlyList<BalanceFacet>>.Failure(gain.Error!);

        var spent    = drain.Value!.ToDictionary(c => c.CurrencyCode, c => c.Total);
        var received = gain.Value!.ToDictionary(c => c.CurrencyCode, c => c.Total);

        return Result<IReadOnlyList<BalanceFacet>>.Success(spent.Keys.Union(received.Keys)
            .Select(code => new BalanceFacet
            {
                CurrencyCode = code,
                Spent        = spent.GetValueOrDefault(code),
                Received     = received.GetValueOrDefault(code),
            })
            .OrderByDescending(b => b.Spent + b.Received)
            .ThenBy(b => b.CurrencyCode, StringComparer.Ordinal)
            .ToList());
    }

    public async Task<Result<DaySpan?>> FetchDrainVsGainDaysAsync(ReportFilter filter)
    {
        var expenses = await FetchTransactionDaysAsync(TransactionType.Expense, filter);
        if (!expenses.IsSuccess)
            return Result<DaySpan?>.Failure(expenses.Error!);

        var income = await FetchTransactionDaysAsync(TransactionType.Income, filter);
        if (!income.IsSuccess)
            return Result<DaySpan?>.Failure(income.Error!);

        var spans = new[] { expenses.Value, income.Value }.OfType<DaySpan>().ToList();
        return Result<DaySpan?>.Success(spans.Count == 0
            ? null
            : new DaySpan(spans.Min(s => s.First), spans.Max(s => s.Last)));
    }

    /// <summary>The currencies of the filter as the repository takes them; nothing chosen is no filter.</summary>
    private static IReadOnlyCollection<string>? CurrenciesOf(ReportFilter filter) =>
        filter.Currencies.IsEmpty ? null : filter.Currencies.Codes;

    /// <summary>The tags of the filter as the repository takes them; nothing chosen is no filter.</summary>
    private static TransactionTagFilter? TagsOf(ReportFilter filter) =>
        filter.Tags.IsEmpty ? null : new TransactionTagFilter(filter.Tags.Ids, filter.Tags.Match == TagMatch.All);

    private static DateOnly LocalDayOf(long utcTicks, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(new DateTimeOffset(utcTicks, TimeSpan.Zero), zone).DateTime);

    /// <summary>
    /// The period as the range of UTC ticks that the repository takes: from the first moment of its first day (included) to the first moment of
    /// the day after its last day (not included), both of the local time zone; an end of the period that is open is null.
    /// </summary>
    private (long? From, long? To) UtcTicksOf(ReportPeriod period)
    {
        var zone  = time.LocalTimeZone;
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        var days  = period.Resolve(today);

        long? from = days.From is { } first ? StartOfDay(first, zone) : null;
        long? to   = days.To is { } last && last < DateOnly.MaxValue ? StartOfDay(last.AddDays(1), zone) : null;
        return (from, to);
    }

    /// <summary>
    /// The first moment of a day in UTC ticks. A day whose midnight the clock skips begins where the clock jumps, and a midnight that comes twice
    /// (the clock goes back) counts the first time, so that every moment of the day belongs to it.
    /// </summary>
    private static long StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        var offset   = zone.IsAmbiguousTime(midnight) ? zone.GetAmbiguousTimeOffsets(midnight).Max() : zone.GetUtcOffset(midnight);
        return midnight.Ticks - offset.Ticks;
    }

    /// <summary>The currencies that have something to report, the one with the largest total first.</summary>
    private static IReadOnlyList<CurrencyFacet> Rank(IEnumerable<CurrencyFacet> currencies) => currencies
        .Where(c => c.Total > 0)
        .OrderByDescending(c => c.Total)
        .ThenBy(c => c.CurrencyCode, StringComparer.Ordinal)
        .ToList();

    /// <summary>One currency: the amounts of the same row (null: the amounts without a category or counterparty) added up, the rows largest first.</summary>
    private static CurrencyFacet BuildCurrency(
        string currencyCode, IEnumerable<(Guid? Key, decimal Amount)> parts, Func<Guid, string> nameOf, string noName)
    {
        var amounts = parts
            .GroupBy(p => p.Key)
            .Select(g => (Key: g.Key, Amount: g.Sum(p => p.Amount)))
            .Where(r => r.Amount > 0)
            .ToList();
        var total = amounts.Sum(r => r.Amount);

        var rows = amounts
            .Select(r => new FacetRow
            {
                Id     = r.Key,
                Name   = r.Key is { } id ? nameOf(id) : noName,
                Amount = r.Amount,
                Share  = r.Amount / total,
            })
            .OrderByDescending(r => r.Amount)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new CurrencyFacet { CurrencyCode = currencyCode, Total = total, Rows = rows };
    }

    /// <summary>The category that a row stands for: the category itself, or its top-level one when subcategories are grouped. A category that is gone is no category.</summary>
    private static Guid? RowKey(Guid? categoryId, Dictionary<Guid, Category> byId, bool group)
    {
        if (categoryId is not { } id || !byId.ContainsKey(id))
            return null;
        return group ? TopLevelOf(id, byId) : id;
    }

    /// <summary>The top-level category of a category; a loop of parents (that the application never makes) ends the walk instead of hanging it.</summary>
    private static Guid TopLevelOf(Guid id, Dictionary<Guid, Category> byId)
    {
        var seen = new HashSet<Guid> { id };
        while (byId[id].ParentId is { } parentId && byId.ContainsKey(parentId) && seen.Add(parentId))
            id = parentId;
        return id;
    }

    /// <summary>"Cars → Fuel": the names from the top-level category down to the category.</summary>
    private static string PathOf(Guid id, Dictionary<Guid, Category> byId)
    {
        var names = new List<string> { byId[id].Name };
        var seen  = new HashSet<Guid> { id };
        while (byId[id].ParentId is { } parentId && byId.ContainsKey(parentId) && seen.Add(parentId))
        {
            names.Add(byId[parentId].Name);
            id = parentId;
        }
        names.Reverse();
        return string.Join(PathSeparator, names);
    }
}
