using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Repositories;

public class CounterpartyRepository(AppDbContext context) : Repository<CounterpartyEntity>(context);
