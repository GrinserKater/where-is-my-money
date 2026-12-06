using Avalonia.Platform.Storage;
using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Desktop.Services;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>Starting the import from Debit&amp;Credit: the item of the menu, the folders, the file chooser and "Show in Finder".</summary>
public class DebitAndCreditImportMenuTests
{
    private static string DesktopFile(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop", name)))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "WhereIsMyMoney.Desktop", name));
    }

    // ── The menu (native, so only its definition can be checked here) ───────────────────

    [Fact]
    public void TheMenu_HasAccountImportFromDebitAndCredit()
    {
        var xaml = DesktopFile("Views/MainWindow.axaml");

        var account = xaml.IndexOf("<NativeMenuItem Header=\"Account\">", StringComparison.Ordinal);
        var import  = xaml.IndexOf("<NativeMenuItem Header=\"Import\">", StringComparison.Ordinal);
        var item    = xaml.IndexOf("<NativeMenuItem Header=\"From Debit&amp;Credit…\"", StringComparison.Ordinal);
        Assert.True(account >= 0 && import > account && item > import, "Account > Import > From Debit&Credit… is missing");
        Assert.Contains("Command=\"{Binding ImportFromDebitAndCreditCommand}\"", xaml[item..]);
    }

    [Fact]
    public async Task TheItem_OpensTheWindow_AndReadsTheLiveDatabase()
    {
        using var f = new DebitAndCreditFixture();
        f.PlaceLiveDatabase();
        var vm = f.Wimm.CreateMainViewModel(debitAndCredit: f.Agent);

        await vm.ImportFromDebitAndCreditCommand.ExecuteAsync(null);

        var window = Assert.IsType<DebitAndCreditImportViewModel>(vm.ActiveOverlay);
        Assert.Equal(DebitAndCreditImportStage.Choosing, window.Stage);
        Assert.Equal(new DebitAndCreditLocator(f.Home).DatabasePath, window.SourcePath);
    }

    [Fact]
    public async Task TheItem_IsDisabledWhileAnotherWindowIsOpen_AndEnabledAgain()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.Wimm.CreateMainViewModel(debitAndCredit: f.Agent);
        Assert.True(vm.ImportFromDebitAndCreditCommand.CanExecute(null));

        vm.ActiveOverlay = new TagManagementViewModel(f.Wimm.Tags, () => { });
        Assert.False(vm.ImportFromDebitAndCreditCommand.CanExecute(null));

        vm.CloseOverlayCommand.Execute(null);
        Assert.True(vm.ImportFromDebitAndCreditCommand.CanExecute(null));
        await Task.CompletedTask;
    }

    [Fact]
    public void TheItem_TellsTheMenuWhenItChanges()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.Wimm.CreateMainViewModel(debitAndCredit: f.Agent);
        var changes = 0;
        vm.ImportFromDebitAndCreditCommand.CanExecuteChanged += (_, _) => changes++;

        vm.ActiveOverlay = new TagManagementViewModel(f.Wimm.Tags, () => { });
        Assert.Equal(1, changes);

        vm.ActiveOverlay = null;
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task TheItem_IsDisabledWhileItsOwnWindowIsOpen()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.Wimm.CreateMainViewModel(debitAndCredit: f.Agent);

        await vm.ImportFromDebitAndCreditCommand.ExecuteAsync(null);

        Assert.False(vm.ImportFromDebitAndCreditCommand.CanExecute(null));
    }

    [Fact]
    public async Task Escape_DoesNotCloseTheWindow_WhileItImports()
    {
        using var f = new DebitAndCreditFixture();
        f.PlaceLiveDatabase();
        var gate = new TaskCompletionSource<WhereIsMyMoney.Shared.Results.Result<DebitAndCreditImportSummary>>();
        f.Steerable.OnImport = () => gate.Task;
        var vm = f.Wimm.CreateMainViewModel(debitAndCredit: f.Steerable);
        await vm.ImportFromDebitAndCreditCommand.ExecuteAsync(null);
        var window = (DebitAndCreditImportViewModel)vm.ActiveOverlay!;

        var running = window.ImportCommand.ExecuteAsync(null);
        vm.CloseOverlayCommand.Execute(null);

        Assert.Same(window, vm.ActiveOverlay);
        gate.SetResult(WhereIsMyMoney.Shared.Results.Result<DebitAndCreditImportSummary>.Success(new DebitAndCreditImportSummary()));
        await running;
        vm.CloseOverlayCommand.Execute(null);
        Assert.Null(vm.ActiveOverlay);
    }

    [Fact]
    public async Task AfterAnImport_ClosingTheWindow_ShowsTheNewAccountsInTheSidebar()
    {
        using var f = new DebitAndCreditFixture();
        f.PlaceLiveDatabase();
        var vm = f.Wimm.CreateMainViewModel(debitAndCredit: f.Agent);
        await vm.LoadAsync();
        await vm.ImportFromDebitAndCreditCommand.ExecuteAsync(null);
        var window = (DebitAndCreditImportViewModel)vm.ActiveOverlay!;
        await window.ImportCommand.ExecuteAsync(null);

        await window.CloseCommand.ExecuteAsync(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Contains("Cash", vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Select(a => a.Name));
    }

    [Fact]
    public async Task AfterAnImport_EscapeInTheResult_ReloadsToo()
    {
        using var f = new DebitAndCreditFixture();
        f.PlaceLiveDatabase();
        var vm = f.Wimm.CreateMainViewModel(debitAndCredit: f.Agent);
        await vm.LoadAsync();
        await vm.ImportFromDebitAndCreditCommand.ExecuteAsync(null);
        await ((DebitAndCreditImportViewModel)vm.ActiveOverlay!).ImportCommand.ExecuteAsync(null);

        vm.CloseOverlayCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        for (var i = 0; i < 100 && !vm.HiddenAccounts.Any(a => a.Name == "Cash"); i++)
            await Task.Delay(20);
        Assert.Contains(vm.HiddenAccounts, a => a.Name == "Cash");
    }

    // ── Folders, registration ───────────────────────────────────────────────────────────

    [Fact]
    public void TheLogs_AreInAFolderOfTheDataFolder()
    {
        Assert.Equal(Path.Combine(AppDataFolder.Current, "import-logs"), AppDataFolder.ImportLogsFolder);
    }

    [Fact]
    public void TheHomeFolder_IsTheOneOfTheUser_AndIsGivenByTheDataFolderHelperOnly()
    {
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), AppDataFolder.UserHomeFolder);
    }

    [Fact]
    public void TheApplication_RegistersTheImportWithTheseFolders()
    {
        var code = DesktopFile("App.axaml.cs");

        Assert.Contains("AddDebitAndCreditImport(AppDataFolder.UserHomeFolder, AppDataFolder.ImportLogsFolder)", code);
        Assert.Contains("IFileRevealer", code);
    }

    // ── The file chooser and "Show in Finder" ───────────────────────────────────────────

    [Fact]
    public void TheFileChooser_OffersTheDatabaseTheBackupsAndAllFiles()
    {
        var types = AvaloniaFilePicker.DebitAndCreditFileTypes;

        Assert.Equal(["Debit&Credit database or backup", FilePickerFileTypes.All.Name], types.Select(t => t.Name));
        Assert.Equal(["*.sqlite", "*.dcbackup"], types[0].Patterns);
        Assert.Same(FilePickerFileTypes.All, types[1]);
    }

    [Fact]
    public void ShowInFinder_SelectsTheFile_WithoutAShell()
    {
        Assert.Equal(["-R", "/a b/c.log"], FinderFileRevealer.Arguments("/a b/c.log"));
    }
}
