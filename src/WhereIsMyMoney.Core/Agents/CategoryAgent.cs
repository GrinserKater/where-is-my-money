using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class CategoryAgent(CategoryRepository repository, ITransactionAgent transactionAgent) : ICategoryAgent
{
    public async Task<Result<IReadOnlyList<Category>>> FetchAllAsync()
    {
        var result = await repository.FetchAllAsync();
        if (!result.IsSuccess)
            return Result<IReadOnlyList<Category>>.Failure(result.Error!);
        return Result<IReadOnlyList<Category>>.Success(
            result.Value!.Select(e => e.ToModel()).ToList());
    }

    public Task<Result<int>> CountTransactionsAsync(Guid categoryId) =>
        transactionAgent.CountByCategoryAsync(categoryId);

    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() =>
        transactionAgent.FetchCountsByCategoryAsync();

    public Task<Result> AddAsync(Category category) =>
        repository.AddAsync(category.ToEntity());

    public async Task<Result> UpdateAsync(Category category)
    {
        var current = await repository.GetByIdAsync(c => c.Id == category.Id);
        if (!current.IsSuccess) return Result.Failure(current.Error!);
        if (current.Value is null) return Result.Failure(new InvalidOperationException("Category not found."));

        if (current.Value.ParentId != category.ParentId)
        {
            var parentCheck = await ValidateNewParentAsync(category);
            if (!parentCheck.IsSuccess) return parentCheck;
        }

        return await repository.UpdateAsync(category.ToEntity());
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

    public async Task<Result> DeleteAsync(Category category)
    {
        var activeChildren = await repository.HasActiveChildrenAsync(category.Id);
        if (!activeChildren.IsSuccess) return Result.Failure(activeChildren.Error!);
        if (activeChildren.Value) return Result.Failure(new InvalidOperationException("This category has active subcategories. Archive or delete them first."));

        var anyChildren = await repository.HasChildrenAsync(category.Id);
        if (!anyChildren.IsSuccess) return Result.Failure(anyChildren.Error!);

        var transactionCount = await transactionAgent.CountByCategoryAsync(category.Id);
        if (!transactionCount.IsSuccess) return Result.Failure(transactionCount.Error!);

        if (anyChildren.Value || transactionCount.Value > 0)
            return await ArchiveAsync(category);

        return await repository.DeleteAsync(category.ToEntity());
    }

    public async Task<Result> ArchiveAsync(Category category)
    {
        var activeChildren = await repository.HasActiveChildrenAsync(category.Id);
        if (!activeChildren.IsSuccess) return Result.Failure(activeChildren.Error!);
        if (activeChildren.Value) return Result.Failure(new InvalidOperationException("Cannot archive a category that has active subcategories."));

        return await repository.UpdateAsync((category with { IsArchived = true }).ToEntity());
    }

    public async Task<Result> UnarchiveAsync(Category category)
    {
        if (category.ParentId is { } parentId)
        {
            var parent = await repository.GetByIdAsync(c => c.Id == parentId);
            if (!parent.IsSuccess) return Result.Failure(parent.Error!);
            if (parent.Value?.IsArchived == true)
                return Result.Failure(new InvalidOperationException("Unarchive the parent category first."));
        }

        return await repository.UpdateAsync((category with { IsArchived = false }).ToEntity());
    }
}
