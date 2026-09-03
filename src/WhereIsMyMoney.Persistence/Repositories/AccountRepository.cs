using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Repositories;

public class AccountRepository(AppDbContext context) : Repository<AccountEntity>(context)
{
    public Task<Result<IReadOnlyList<AccountEntity>>> FetchAllWithDetailsAsync() =>
        FetchAllAsync(a => a.Currency, a => a.Folder);

    public Task<Result<AccountEntity?>> FetchByIdWithDetailsAsync(Guid id) =>
        GetByIdAsync(a => a.Id == id, a => a.Currency, a => a.Folder);
}
