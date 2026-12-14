using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class ReportAgent(TransactionRepository transactions, CategoryRepository categories) : IReportAgent
{
    private const string PathSeparator = " → ";

    public async Task<Result<IReadOnlyList<CurrencySpending>>> FetchSpendingByCategoryAsync(bool groupSubcategories)
    {
        var sums = await transactions.FetchExpenseSumsByCategoryAsync();
        if (!sums.IsSuccess)
            return Result<IReadOnlyList<CurrencySpending>>.Failure(sums.Error!);

        var all = await categories.FetchAllAsync();
        if (!all.IsSuccess)
            return Result<IReadOnlyList<CurrencySpending>>.Failure(all.Error!);

        var byId = all.Value!.Select(c => c.ToModel()).ToDictionary(c => c.Id);

        var report = sums.Value!
            .GroupBy(s => s.CurrencyCode)
            .Select(currency => BuildCurrency(currency.Key, currency, byId, groupSubcategories))
            .Where(c => c.Total > 0)
            .OrderByDescending(c => c.Total)
            .ThenBy(c => c.CurrencyCode, StringComparer.Ordinal)
            .ToList();
        return Result<IReadOnlyList<CurrencySpending>>.Success(report);
    }

    private static CurrencySpending BuildCurrency(
        string currencyCode, IEnumerable<ExpenseSum> sums, Dictionary<Guid, Category> byId, bool group)
    {
        var amounts = sums
            .GroupBy(s => RowKey(s.CategoryId, byId, group))
            .Select(g => (Key: g.Key, Amount: g.Sum(s => s.Total)))
            .Where(r => r.Amount > 0)
            .ToList();
        var total = amounts.Sum(r => r.Amount);

        var rows = amounts
            .Select(r => new SpendingRow
            {
                CategoryId = r.Key,
                Name       = r.Key is { } id ? group ? byId[id].Name : PathOf(id, byId) : SpendingRow.NoCategoryName,
                Amount     = r.Amount,
                Share      = r.Amount / total,
            })
            .OrderByDescending(r => r.Amount)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new CurrencySpending { CurrencyCode = currencyCode, Total = total, Rows = rows };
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
