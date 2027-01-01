using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The screen "Prompt for AI": a text field for the user's own prompt, and a button that copies it. The app writes no prompt of its own. The
/// text is kept on the phone while it is typed, so the user adds it once, and whatever it is changed to is what is read the next time. The
/// text cannot be changed while the kept one is not read: writing over it would lose it.
/// </summary>
public partial class ImportPromptViewModel : ViewModelBase
{
    private readonly IPromptStore               _store;
    private readonly Func<string, Task<bool>>   _copy;
    private readonly Action                     _onClose;

    private string? _pending;
    private Task    _saving = Task.CompletedTask;

    /// <param name="copy">Puts a text in the clipboard of the system; true when it was done.</param>
    /// <param name="onClose">Closes the screen.</param>
    public ImportPromptViewModel(IPromptStore store, Func<string, Task<bool>> copy, Action onClose)
    {
        _store   = store;
        _copy    = copy;
        _onClose = onClose;
    }

    public string Title => "Prompt for AI";

    /// <summary>The prompt as typed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>The kept prompt was read, so the text can be changed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    public partial bool IsLoaded { get; private set; }

    /// <summary>What went wrong while the kept prompt was read (null when it was read).</summary>
    [ObservableProperty]
    public partial string? LoadError { get; private set; }

    /// <summary>The last try to keep the text failed; goes away when a later one works.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveError))]
    public partial string? SaveError { get; private set; }

    public bool HasSaveError => SaveError is not null;

    /// <summary>What the last "Copy prompt" did ("Prompt copied" or that it could not be done).</summary>
    [ObservableProperty]
    public partial string? CopyMessage { get; private set; }

    /// <summary>Reads the kept prompt.</summary>
    [RelayCommand]
    private async Task Load()
    {
        LoadError = null;
        IsLoaded  = false;

        var result = await _store.LoadAsync();
        if (!result.IsSuccess)
        {
            LoadError = "Failed to read the saved prompt. Please try again.";
            return;
        }

        // the text that was read is not kept again: it is set while IsLoaded is still off
        Text     = result.Value ?? string.Empty;
        IsLoaded = true;
    }

    partial void OnTextChanged(string value)
    {
        CopyMessage = null;
        if (!IsLoaded)
            return;

        _pending = value;
        if (_saving.IsCompleted)
            _saving = SaveLoopAsync();
    }

    /// <summary>Keeps the latest text; a text typed while one is being kept waits for it, and only the last one is kept.</summary>
    private async Task SaveLoopAsync()
    {
        while (_pending is { } text)
        {
            _pending = null;
            var result = await _store.SaveAsync(text);
            SaveError = result.IsSuccess ? null : "Failed to save the prompt on this phone.";
        }
    }

    /// <summary>Waits until everything that was typed is kept.</summary>
    public async Task FlushAsync()
    {
        while (!_saving.IsCompleted)
            await _saving;
    }

    private bool CanCopy() => IsLoaded && !string.IsNullOrWhiteSpace(Text);

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task Copy()
    {
        var done = await _copy(Text);
        CopyMessage = done ? "Prompt copied" : "The prompt could not be copied.";
    }

    /// <summary>Leaves the screen once the text is kept.</summary>
    [RelayCommand]
    private async Task Close()
    {
        await FlushAsync();
        _onClose();
    }
}
