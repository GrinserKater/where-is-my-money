using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Seeding;

namespace WhereIsMyMoney.Core;

public static class CoreStartup
{
    public static void InitializeDatabase(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.Migrate();
        DatabaseSeeder.Seed(db);
    }
}
