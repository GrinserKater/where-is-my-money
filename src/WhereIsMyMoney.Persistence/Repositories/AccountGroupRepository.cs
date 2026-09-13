using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Repositories;

public class AccountGroupRepository(AppDbContext context) : Repository<AccountGroupEntity>(context);
