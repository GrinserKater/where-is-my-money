using Microsoft.Extensions.DependencyInjection;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Persistence;

namespace WhereIsMyMoney.Core;

public static class CoreServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCoreServices(string dbPath)
        {
            services.AddPersistenceServices(dbPath);

            services.AddScoped<IAccountAgent, AccountAgent>();
            services.AddScoped<IAccountGroupAgent, AccountGroupAgent>();
            services.AddScoped<ICurrencyAgent, CurrencyAgent>();
            services.AddScoped<ITransactionAgent, TransactionAgent>();
            services.AddScoped<ICategoryAgent, CategoryAgent>();
            services.AddScoped<ICounterpartyAgent, CounterpartyAgent>();
            services.AddScoped<ITagAgent, TagAgent>();
            services.AddScoped<ITransactionImportAgent, TransactionImportAgent>();

            return services;
        }
    }
}
