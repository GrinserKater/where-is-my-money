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

    public Task<Result> AddAsync(Category category) =>
        repository.AddAsync(category.ToEntity());

    public Task<Result> UpdateAsync(Category category) =>
        repository.UpdateAsync(category.ToEntity());

    public async Task<Result> DeleteAsync(Category category)
    {
        var childCheck = await repository.HasChildrenAsync(category.Id);
        if (!childCheck.IsSuccess) return Result.Failure(childCheck.Error!);
        if (childCheck.Value) return Result.Failure(new InvalidOperationException("Nie można usunąć kategorii, która ma podkategorie."));

        var clearResult = await transactionAgent.ClearCategoryAsync(category.Id);
        if (!clearResult.IsSuccess) return clearResult;

        return await repository.DeleteAsync(category.ToEntity());
    }
}
