using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<CurrencyEntity> Currencies => Set<CurrencyEntity>();
    public DbSet<AccountFolderEntity> AccountFolders => Set<AccountFolderEntity>();
    public DbSet<AccountEntity> Accounts => Set<AccountEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
