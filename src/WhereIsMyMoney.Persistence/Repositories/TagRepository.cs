using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Repositories;

public class TagRepository(AppDbContext context) : Repository<TagEntity>(context);
