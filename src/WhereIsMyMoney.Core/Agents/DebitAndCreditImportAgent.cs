using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class DebitAndCreditImportAgent(
    DebitAndCreditLocator locator,
    DebitAndCreditReader reader,
    TransactionImportRepository repository,
    IAccountAgent accountAgent,
    ICurrencyAgent currencyAgent,
    ICategoryAgent categoryAgent,
    ICounterpartyAgent counterpartyAgent,
    ITagAgent tagAgent,
    DebitAndCreditImportLog log,
    TimeProvider time) : IDebitAndCreditImportAgent
{
    public async Task<Result<DebitAndCreditSource>> ReadAsync(string? path = null)
    {
        if (path is null)
        {
            var located = locator.Locate();
            if (!located.IsSuccess) return Result<DebitAndCreditSource>.Failure(Known(located.Error!));
            path = located.Value!;
        }

        var file = path;
        var read = await Task.Run(() => reader.Read(file));
        if (!read.IsSuccess) return Result<DebitAndCreditSource>.Failure(Known(read.Error!));

        var accounts = await accountAgent.FetchAllAccountsAsync();
        if (!accounts.IsSuccess) return Result<DebitAndCreditSource>.Failure(accounts.Error!);
        var currencies = await currencyAgent.FetchAllCurrenciesAsync();
        if (!currencies.IsSuccess) return Result<DebitAndCreditSource>.Failure(currencies.Error!);
        var categories = await categoryAgent.FetchAllAsync();
        if (!categories.IsSuccess) return Result<DebitAndCreditSource>.Failure(categories.Error!);
        var counterparties = await counterpartyAgent.FetchAllAsync();
        if (!counterparties.IsSuccess) return Result<DebitAndCreditSource>.Failure(counterparties.Error!);
        var tags = await tagAgent.FetchAllAsync();
        if (!tags.IsSuccess) return Result<DebitAndCreditSource>.Failure(tags.Error!);
        var imported = await repository.FetchImportedIdsAsync(ExternalSources.DebitAndCredit);
        if (!imported.IsSuccess) return Result<DebitAndCreditSource>.Failure(imported.Error!);

        var context = new DebitAndCreditImportContext
        {
            Accounts               = accounts.Value!,
            Currencies             = currencies.Value!,
            Categories             = categories.Value!,
            Counterparties         = counterparties.Value!,
            Tags                   = tags.Value!,
            ImportedTransactionIds = imported.Value!,
        };
        var defaults = read.Value!.Accounts.ToDictionary(a => a.Id, a => DebitAndCreditImportPlanner.DefaultChoice(a, context.Accounts));
        return Result<DebitAndCreditSource>.Success(new DebitAndCreditSource(path, read.Value!, context, defaults));
    }

    /// <summary>A failure of the reader as the layers above know it (they do not know the layer below).</summary>
    private static Exception Known(Exception error) => error is DebitAndCreditException e
        ? new DebitAndCreditSourceException(e.Kind switch
        {
            DebitAndCreditErrorKind.NotFound      => DebitAndCreditSourceError.NotFound,
            DebitAndCreditErrorKind.Unreadable    => DebitAndCreditSourceError.Unreadable,
            DebitAndCreditErrorKind.UnknownSchema => DebitAndCreditSourceError.UnknownSchema,
            _                                     => DebitAndCreditSourceError.Damaged,
        }, e.Message, e)
        : error;

    public DebitAndCreditImportPlan Plan(DebitAndCreditSource source, DebitAndCreditImportRequest request) =>
        DebitAndCreditImportPlanner.Plan(source.Data, source.Context, request);

    public async Task<Result<DebitAndCreditImportSummary>> ImportAsync(DebitAndCreditSource source, DebitAndCreditImportRequest request)
    {
        var plan = Plan(source, request);

        if (plan.NewAccounts.Count > 0 || plan.Transactions.Count > 0)
        {
            // The whole import happens at one moment.
            var now = time.GetUtcNow();
            var saved = await repository.SaveAsync(
                plan.NewAccounts.Select(a => a.ToEntity()).ToList(),
                plan.NewCategories.Select(c => c.ToEntity()).ToList(),
                plan.NewCounterparties.Select(c => c.ToEntity()).ToList(),
                plan.NewTags.Select(t => t.ToEntity()).ToList(),
                plan.Transactions.Select(t => (t with { ImportedAt = now, CreatedAt = now, UpdatedAt = now }).ToEntity()).ToList());
            if (!saved.IsSuccess) return Result<DebitAndCreditImportSummary>.Failure(saved.Error!);
        }

        var summary = DebitAndCreditImportSummary.FromPlan(plan);
        if (plan.Omitted.Count + plan.Errors.Count == 0)
            return Result<DebitAndCreditImportSummary>.Success(summary);

        // The data is stored already: a log that cannot be written must not undo the import.
        var written = log.Write(DebitAndCreditImportLog.Format(source, request, plan, summary, time.GetLocalNow()));
        return Result<DebitAndCreditImportSummary>.Success(written.IsSuccess
            ? summary with { LogPath = written.Value }
            : summary with { LogError = written.Error!.Message });
    }
}
