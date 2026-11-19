using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class CounterpartyAgent(CounterpartyRepository repository, ITransactionAgent transactionAgent)
    : ArchivableAgent<Counterparty, CounterpartyEntity>(repository), ICounterpartyAgent
{
    protected override Counterparty ToModel(CounterpartyEntity entity) => entity.ToModel();
    protected override CounterpartyEntity ToEntity(Counterparty model) => model.ToEntity();
    protected override Guid IdOf(Counterparty model) => model.Id;
    protected override Counterparty WithArchived(Counterparty model, bool isArchived) => model with { IsArchived = isArchived };

    public override Task<Result<int>> CountTransactionsAsync(Guid id) =>
        transactionAgent.CountByCounterpartyAsync(id);

    public override Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() =>
        transactionAgent.FetchCountsByCounterpartyAsync();
}
