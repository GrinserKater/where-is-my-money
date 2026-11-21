using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class TagAgent(TagRepository repository, ITransactionAgent transactionAgent)
    : ArchivableAgent<Tag, TagEntity>(repository), ITagAgent
{
    protected override Tag ToModel(TagEntity entity) => entity.ToModel();
    protected override TagEntity ToEntity(Tag model) => model.ToEntity();
    protected override Guid IdOf(Tag model) => model.Id;
    protected override Tag WithArchived(Tag model, bool isArchived) => model with { IsArchived = isArchived };

    public override Task<Result> AddAsync(Tag item) =>
        Validate(item) ?? base.AddAsync(item);

    public override Task<Result> UpdateAsync(Tag item) =>
        Validate(item) ?? base.UpdateAsync(item);

    public override Task<Result<int>> CountTransactionsAsync(Guid id) =>
        transactionAgent.CountByTagAsync(id);

    public override Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() =>
        transactionAgent.FetchCountsByTagAsync();

    private static Task<Result>? Validate(Tag tag)
    {
        if (string.IsNullOrWhiteSpace(tag.Name))
            return Task.FromResult(Result.Failure(new InvalidOperationException("A tag needs a name.")));
        if (tag.Name.Trim().Length > Tag.MaxNameLength)
            return Task.FromResult(Result.Failure(
                new InvalidOperationException($"A tag name can have at most {Tag.MaxNameLength} characters.")));
        return null;
    }
}
