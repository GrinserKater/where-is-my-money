using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Desktop.Services;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// The first step of the import of transactions from JSON (#99): the JSON is pasted into a box or loaded from a file into it
/// (and can be edited there). "Inspect" hands the text over to whoever shows what importing it would do.
/// </summary>
public partial class ImportInputViewModel : ViewModelBase
{
    private readonly IFilePicker                _picker;
    private readonly Func<string, Task<string?>> _onInspect;
    private readonly Action                     _onClose;

    public string Title => "Import Transactions";

    /// <param name="picker">Chooses the file for "From file".</param>
    /// <param name="onInspect">Inspects the text; returns the message to show when that did not work, null otherwise.</param>
    /// <param name="onClose">Closes the dialog.</param>
    public ImportInputViewModel(IFilePicker picker, Func<string, Task<string?>> onInspect, Action onClose)
    {
        _picker    = picker;
        _onInspect = onInspect;
        _onClose   = onClose;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InspectCommand))]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>What went wrong with the last "From file" or "Inspect"; goes away when the text changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; set; }

    /// <summary>The text is being inspected: no file can be chosen meanwhile ("Inspect" itself cannot run twice at once).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FromFileCommand))]
    public partial bool IsBusy { get; set; }

    public bool HasMessage => Message is not null;

    partial void OnTextChanged(string value) => Message = null;

    private bool CanInspect() => !string.IsNullOrWhiteSpace(Text);

    [RelayCommand(CanExecute = nameof(CanInspect))]
    private async Task Inspect()
    {
        // The button follows CanInspect, but the command can also be run directly.
        if (!CanInspect()) return;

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

    [RelayCommand(CanExecute = nameof(CanChooseFile))]
    private async Task FromFile()
    {
        var file = await _picker.PickJsonFileAsync();
        if (file is null) return;

        if (file.Text is null)
        {
            Message = $"The file could not be read: {file.ReadError}";
            return;
        }

        Text    = file.Text;
        Message = null;   // the same text as before does not change the property, so the message is cleared here as well
    }

    private bool CanChooseFile() => !IsBusy;

    [RelayCommand]
    private void Cancel() => _onClose();
}
