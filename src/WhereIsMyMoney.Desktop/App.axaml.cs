using System;
using System.IO;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using WhereIsMyMoney.Core;
using WhereIsMyMoney.Desktop.Platform;
using WhereIsMyMoney.Desktop.Services;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop;

public partial class App : Application
{
    public IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnAboutClick(object? sender, EventArgs e)
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow.DataContext: MainViewModel vm })
            vm.ShowAboutCommand.Execute(null);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WhereIsMyMoney", "data.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        var services = new ServiceCollection();
        services.AddCoreServices(dbPath);
        services.AddSingleton<AvaloniaFilePicker>();
        services.AddSingleton<IFilePicker>(sp => sp.GetRequiredService<AvaloniaFilePicker>());
        services.AddTransient<MainViewModel>();
        Services = services.BuildServiceProvider();

        Services.InitializeDatabase();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = Services.GetRequiredService<MainViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = vm };
            Services.GetRequiredService<AvaloniaFilePicker>().Owner = desktop.MainWindow;
            _ = vm.LoadAsync();
        }

        MacDockIcon.Apply();

        base.OnFrameworkInitializationCompleted();
    }
}
