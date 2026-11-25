using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class TransactionImportAgent(
    TransactionImportRepository repository,
    IAccountAgent accountAgent,
    ICurrencyAgent currencyAgent,
    ICategoryAgent categoryAgent,
    ICounterpartyAgent counterpartyAgent,
    ITagAgent tagAgent) : ITransactionImportAgent
{
    public async Task<Result<ImportPlan>> PrepareAsync(Guid accountId, string json)
    {
        var file = TransactionImportParser.Parse(json);
        if (file.FileError is not null)
            return Result<ImportPlan>.Success(new ImportPlan { FileError = file.FileError });

        var account = await accountAgent.FetchAccountByIdAsync(accountId);
        if (!account.IsSuccess) return Result<ImportPlan>.Failure(account.Error!);
        if (account.Value is null)
            return Result<ImportPlan>.Failure(new InvalidOperationException("The account was not found."));

        var currencies = await currencyAgent.FetchAllCurrenciesAsync();
        if (!currencies.IsSuccess) return Result<ImportPlan>.Failure(currencies.Error!);
        var categories = await categoryAgent.FetchAllAsync();
        if (!categories.IsSuccess) return Result<ImportPlan>.Failure(categories.Error!);
        var counterparties = await counterpartyAgent.FetchAllAsync();
        if (!counterparties.IsSuccess) return Result<ImportPlan>.Failure(counterparties.Error!);
        var tags = await tagAgent.FetchAllAsync();
        if (!tags.IsSuccess) return Result<ImportPlan>.Failure(tags.Error!);

        var context = new ImportContext
        {
            Account        = account.Value,
            Currencies     = currencies.Value!,
            Categories     = categories.Value!,
            Counterparties = counterparties.Value!,
            Tags           = tags.Value!,
            TimeZone       = TimeZoneInfo.Local,
        };
        return Result<ImportPlan>.Success(TransactionImportPlanner.Plan(file, context));
    }

    public async Task<Result<int>> ImportAsync(ImportPlan plan)
    {
        if (plan.HasErrors)
            return Failure("The import has problems and cannot be done.");
        if (plan.Transactions.Count == 0)
            return Failure("There is nothing to import.");

        var account = await accountAgent.FetchAccountByIdAsync(plan.Transactions[0].AccountId);
        if (!account.IsSuccess) return Result<int>.Failure(account.Error!);
        if (account.Value is null) return Failure("The account was not found.");
        if (account.Value.IsArchived) return Failure("The account is archived: transactions cannot be imported into it.");

        // The whole import happens at one moment.
        var now = DateTimeOffset.UtcNow;
        var transactions = plan.Transactions
            .Select(t => (t with { ImportedAt = now, CreatedAt = now, UpdatedAt = now }).ToEntity())
            .ToList();

        var result = await repository.SaveAsync(
            plan.NewCategories.Select(c => c.ToEntity()),
            plan.NewCounterparties.Select(c => c.ToEntity()),
            plan.NewTags.Select(t => t.ToEntity()),
            transactions);

        return result.IsSuccess
            ? Result<int>.Success(transactions.Count)
            : Result<int>.Failure(result.Error!);

        static Result<int> Failure(string message) => Result<int>.Failure(new InvalidOperationException(message));
    }
}
