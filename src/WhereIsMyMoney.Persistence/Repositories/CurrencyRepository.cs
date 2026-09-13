using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Repositories;

public class CurrencyRepository(AppDbContext context) : Repository<CurrencyEntity>(context);
