using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using WhereIsMyMoney.Android.Services;
using WhereIsMyMoney.Android.Views;
using WhereIsMyMoney.Core;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android;

public partial class App : Avalonia.Application
{
    public IServiceProvider Services { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Directory.CreateDirectory(AppDataFolder.Current);

        // Core and Persistence as they are; the Debit&Credit import is a desktop thing and is not registered here.
        var services = new ServiceCollection();
        services.AddCoreServices(AppDataFolder.DatabasePath);
        services.AddTransient(sp => new AccountListViewModel(
            sp.GetRequiredService<IAccountAgent>(),
            sp.GetRequiredService<IAccountGroupAgent>(),
            sp.GetRequiredService<ITransactionAgent>(),
            () => Task.Run(() => sp.InitializeDatabase())));
        Services = services.BuildServiceProvider();

        var list  = Services.GetRequiredService<AccountListViewModel>();
        var shell = new ShellViewModel(list);
        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView { DataContext = shell };
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            singleView.MainView = new MainView { DataContext = shell };

        base.OnFrameworkInitializationCompleted();

        _ = list.LoadCommand.ExecuteAsync(null);
    }
}
