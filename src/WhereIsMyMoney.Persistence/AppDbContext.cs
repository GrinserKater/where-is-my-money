using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<CurrencyEntity>     Currencies    => Set<CurrencyEntity>();
    public DbSet<AccountGroupEntity> AccountGroups => Set<AccountGroupEntity>();
    public DbSet<AccountEntity>      Accounts      => Set<AccountEntity>();
    public DbSet<TransactionEntity>  Transactions  => Set<TransactionEntity>();
    public DbSet<CategoryEntity>     Categories    => Set<CategoryEntity>();
    public DbSet<CounterpartyEntity> Counterparties => Set<CounterpartyEntity>();
    public DbSet<TagEntity>              Tags             => Set<TagEntity>();
    public DbSet<TransactionTagEntity>   TransactionTags  => Set<TransactionTagEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
