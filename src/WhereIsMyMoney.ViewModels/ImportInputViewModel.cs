using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The first step of the import of transactions from JSON: the JSON is pasted into a box or loaded from a file into it (and can be edited
/// there). "Inspect" hands the text over to whoever shows what importing it would do; "Prompt for AI" opens the screen of the prompt.
/// </summary>
public partial class ImportInputViewModel : ViewModelBase
{
    /// <summary>The largest file that "From file" reads: an import file is a list of transactions, not a database.</summary>
    public const int MaxFileBytes = 2 * 1024 * 1024;

    private readonly IFilePicker                 _picker;
    private readonly Func<string, Task<string?>> _onInspect;
    private readonly Action                      _onOpenPrompt;
    private readonly Action                      _onClose;

    /// <param name="accountName">The name of the account the transactions are imported into.</param>
    /// <param name="picker">Chooses the file for "From file".</param>
    /// <param name="onInspect">Inspects the text; returns the message to show when that did not work, null otherwise.</param>
    /// <param name="onOpenPrompt">Opens the screen "Prompt for AI".</param>
    /// <param name="onClose">Closes the screen.</param>
    public ImportInputViewModel(
        string accountName, IFilePicker picker, Func<string, Task<string?>> onInspect, Action onOpenPrompt, Action onClose)
    {
        AccountName   = accountName;
        _picker       = picker;
        _onInspect    = onInspect;
        _onOpenPrompt = onOpenPrompt;
        _onClose      = onClose;
    }

    public string Title => "Import Transactions";

    public string AccountName { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InspectCommand))]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>What went wrong with the last "From file" or "Inspect"; goes away when the text changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; set; }

    public bool HasMessage => Message is not null;

    /// <summary>The text is being inspected: no file can be chosen meanwhile (and "Inspect" cannot run twice at once).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FromFileCommand))]
    [NotifyCanExecuteChangedFor(nameof(InspectCommand))]
    public partial bool IsBusy { get; private set; }

    partial void OnTextChanged(string value) => Message = null;

    private bool CanInspect() => !IsBusy && !string.IsNullOrWhiteSpace(Text);

    [RelayCommand(CanExecute = nameof(CanInspect))]
    private async Task Inspect()
    {
        Message = null;
        IsBusy  = true;
        try
        {
            Message = await _onInspect(Text);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanChooseFile() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanChooseFile))]
    private async Task FromFile()
    {
        var file = await _picker.PickJsonFileAsync(MaxFileBytes);
        if (file is null)
            return;

        if (file.IsTooLarge)
        {
            Message = "The file is too large (max 2 MB).";
            return;
        }

        if (file.Text is null)
        {
            Message = $"The file could not be read: {file.ReadError}";
            return;
        }

        Text    = file.Text;
        Message = null;   // the same text as before does not change the property, so the message is cleared here as well
    }

    [RelayCommand]
    private void OpenPrompt() => _onOpenPrompt();

    [RelayCommand]
    private void Cancel() => _onClose();
}
