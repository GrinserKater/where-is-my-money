using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;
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
            services.TryAddSingleton(TimeProvider.System);

            services.AddScoped<IAccountAgent, AccountAgent>();
            services.AddScoped<IAccountGroupAgent, AccountGroupAgent>();
            services.AddScoped<ICurrencyAgent, CurrencyAgent>();
            services.AddScoped<ITransactionAgent, TransactionAgent>();
            services.AddScoped<ICategoryAgent, CategoryAgent>();
            services.AddScoped<ICounterpartyAgent, CounterpartyAgent>();
            services.AddScoped<ITagAgent, TagAgent>();
            services.AddScoped<ITransactionImportAgent, TransactionImportAgent>();
            services.AddScoped<IReportAgent, ReportAgent>();

            return services;
        }

        /// <summary>The import from Debit&amp;Credit; needs <see cref="AddCoreServices"/>. The folders are given: the application decides where they are.</summary>
        public IServiceCollection AddDebitAndCreditImport(string homeFolder, string importLogFolder)
        {
            services.AddSingleton(new DebitAndCreditLocator(homeFolder));
            services.AddSingleton<DebitAndCreditReader>();
            services.AddScoped(sp => new DebitAndCreditImportLog(importLogFolder, sp.GetRequiredService<TimeProvider>()));
            services.AddScoped<IDebitAndCreditImportAgent, DebitAndCreditImportAgent>();

            return services;
        }
    }
}
