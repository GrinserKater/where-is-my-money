using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPersistenceServices(string dbPath)
        {
            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite($"Data Source={dbPath}"));

            services.AddScoped<AccountRepository>();
            services.AddScoped<AccountGroupRepository>();
            services.AddScoped<CurrencyRepository>();
            services.AddScoped<TransactionRepository>();
            services.AddScoped<CategoryRepository>();
            services.AddScoped<CounterpartyRepository>();
            services.AddScoped<TagRepository>();
            services.AddScoped<TransactionImportRepository>();

            return services;
        }
    }
}
