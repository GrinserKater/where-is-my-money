using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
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

    /// <summary>The one view of the app; the file chooser and the clipboard of the system belong to the window it is in.</summary>
    private MainView? _mainView;

    private TopLevel? TopLevelOfTheApp() => _mainView is null ? null : TopLevel.GetTopLevel(_mainView);

    /// <summary>Puts a text in the clipboard of the system; false when that cannot be done.</summary>
    private async Task<bool> CopyToClipboardAsync(string text)
    {
        try
        {
            if (TopLevelOfTheApp()?.Clipboard is not { } clipboard)
                return false;

            await clipboard.SetTextAsync(text);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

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

        // the import of transactions from JSON opens over the list; the prompt for an AI is kept in a file of the app
        var imports = new ImportLauncher(
            shell,
            Services.GetRequiredService<ITransactionImportAgent>(),
            Services.GetRequiredService<ITransactionAgent>(),
            new AvaloniaFilePicker(TopLevelOfTheApp),
            new FilePromptStore(Path.Combine(AppDataFolder.Current, "import-prompt.txt")),
            CopyToClipboardAsync,
            () => list.RefreshCommand.ExecuteAsync(null));
        list.OpenImport = item => imports.Open(item);

        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => _mainView = new MainView { DataContext = shell };
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            singleView.MainView = _mainView = new MainView { DataContext = shell };

        base.OnFrameworkInitializationCompleted();

        _ = list.LoadCommand.ExecuteAsync(null);
    }
}
