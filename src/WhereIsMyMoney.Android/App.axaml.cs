using System;
using System.IO;
using System.Linq;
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

        // the form of an account opens over the list, and after a save the list is read again
        var launcher = new AccountEditorLauncher(
            shell,
            Services.GetRequiredService<IAccountAgent>(),
            Services.GetRequiredService<IAccountGroupAgent>(),
            Services.GetRequiredService<ICurrencyAgent>(),
            Services.GetRequiredService<ITransactionAgent>(),
            () => list.RefreshCommand.ExecuteAsync(null));
        list.OpenEditor = account => _ = launcher.Open(account);

        // the screen of an account opens over the list; the other side of a transfer is named from the list
        var screens = new AccountScreenLauncher(
            shell,
            Services.GetRequiredService<ITransactionAgent>(),
            Services.GetRequiredService<ICategoryAgent>(),
            Services.GetRequiredService<ICounterpartyAgent>(),
            Services.GetRequiredService<ITagAgent>(),
            Services.GetRequiredService<ICurrencyAgent>(),
            () => list.Accounts.ToList(),
            id => list.Accounts.FirstOrDefault(a => a.Id == id)?.Name,
            () => list.RefreshCommand.ExecuteAsync(null));
        list.OpenAccount = item => _ = screens.Open(item);

        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView { DataContext = shell };
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            singleView.MainView = new MainView { DataContext = shell };

        base.OnFrameworkInitializationCompleted();

        _ = list.LoadCommand.ExecuteAsync(null);
    }
}
