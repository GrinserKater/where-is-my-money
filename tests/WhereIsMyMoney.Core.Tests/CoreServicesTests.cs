using Microsoft.Extensions.DependencyInjection;
using WhereIsMyMoney.Core;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>The registration of the agents of the core.</summary>
public class CoreServicesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wimm-core-services-" + Guid.NewGuid().ToString("N"));

    public CoreServicesTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void TheReportAgent_IsResolved_WithTheCoreServicesAlone()
    {
        var services = new ServiceCollection();
        services.AddCoreServices(Path.Combine(_root, "data.db"));

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope    = provider.CreateScope();

        Assert.IsType<ReportAgent>(scope.ServiceProvider.GetRequiredService<IReportAgent>());
    }
}
