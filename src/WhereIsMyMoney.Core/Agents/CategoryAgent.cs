using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class CategoryAgent(CategoryRepository repository, ITransactionAgent transactionAgent)
    : ArchivableAgent<Category, CategoryEntity>(repository), ICategoryAgent
{
    protected override Category ToModel(CategoryEntity entity) => entity.ToModel();
    protected override CategoryEntity ToEntity(Category model) => model.ToEntity();
    protected override Guid IdOf(Category model) => model.Id;
    protected override Category WithArchived(Category model, bool isArchived) => model with { IsArchived = isArchived };

    public override Task<Result<int>> CountTransactionsAsync(Guid id) =>
        transactionAgent.CountByCategoryAsync(id);

    public override Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() =>
        transactionAgent.FetchCountsByCategoryAsync();

    public override async Task<Result> UpdateAsync(Category item)
    {
        var current = await repository.GetByIdAsync(c => c.Id == item.Id);
        if (!current.IsSuccess) return Result.Failure(current.Error!);
        if (current.Value is null) return Result.Failure(new InvalidOperationException("Category not found."));

        if (current.Value.ParentId != item.ParentId)
        {
            var parentCheck = await ValidateNewParentAsync(item);
            if (!parentCheck.IsSuccess) return parentCheck;
        }

        return await base.UpdateAsync(item);
    }

    protected override Task<Result> ValidateDeleteAsync(Category model) =>
        RequireNoActiveChildrenAsync(model, "This category has active subcategories. Archive or delete them first.");

    protected override Task<Result> ValidateArchiveAsync(Category model) =>
        RequireNoActiveChildrenAsync(model, "Cannot archive a category that has active subcategories.");

    protected override async Task<Result> ValidateUnarchiveAsync(Category model)
    {
        if (model.ParentId is not { } parentId) return Result.Success();

        var parent = await repository.GetByIdAsync(c => c.Id == parentId);
        if (!parent.IsSuccess) return Result.Failure(parent.Error!);
        if (parent.Value?.IsArchived == true)
            return Result.Failure(new InvalidOperationException("Unarchive the parent category first."));

        return Result.Success();
    }

    protected override Task<Result<bool>> HasOtherReferencesAsync(Category model) =>
        repository.HasChildrenAsync(model.Id);

    private async Task<Result> RequireNoActiveChildrenAsync(Category category, string message)
    {
        var activeChildren = await repository.HasActiveChildrenAsync(category.Id);
        if (!activeChildren.IsSuccess) return Result.Failure(activeChildren.Error!);
        if (activeChildren.Value) return Result.Failure(new InvalidOperationException(message));

        return Result.Success();
    }

    private async Task<Result> ValidateNewParentAsync(Category category)
    {
        if (category.ParentId is not { } parentId) return Result.Success();

        if (parentId == category.Id)
            return Result.Failure(new InvalidOperationException("A category cannot be its own parent."));

        var hasChildren = await repository.HasChildrenAsync(category.Id);
        if (!hasChildren.IsSuccess) return Result.Failure(hasChildren.Error!);
        if (hasChildren.Value)
            return Result.Failure(new InvalidOperationException("A category that has subcategories cannot become a subcategory."));

        var parent = await repository.GetByIdAsync(c => c.Id == parentId);
        if (!parent.IsSuccess) return Result.Failure(parent.Error!);
        if (parent.Value is null)
            return Result.Failure(new InvalidOperationException("Parent category not found."));
        if (parent.Value.ParentId is not null)
            return Result.Failure(new InvalidOperationException("A subcategory cannot be a parent."));
        if (parent.Value.IsArchived)
            return Result.Failure(new InvalidOperationException("A category cannot be moved under an archived parent."));

        return Result.Success();
    }
}
