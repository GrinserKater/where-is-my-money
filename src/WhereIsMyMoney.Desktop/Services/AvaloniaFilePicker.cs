using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WhereIsMyMoney.Desktop.Services;

/// <summary>The system dialog for choosing a file, shown over the main window.</summary>
public sealed class AvaloniaFilePicker : IFilePicker
{
    /// <summary>The window the dialog belongs to; set once the window exists.</summary>
    public TopLevel? Owner { get; set; }

    public async Task<PickedFile?> PickJsonFileAsync()
    {
        if (Owner?.StorageProvider is not { CanOpen: true } storage)
            return null;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title          = "Import transactions from JSON",
            AllowMultiple  = false,
            FileTypeFilter =
            [
                new FilePickerFileType("JSON files")
                {
                    Patterns                    = ["*.json"],
                    MimeTypes                   = ["application/json"],
                    AppleUniformTypeIdentifiers = ["public.json"],
                },
            ],
        });
        if (files.Count == 0)
            return null;

        var file = files[0];
        try
        {
            await using var stream = await file.OpenReadAsync();
            // A byte mark at the start is recognised; bytes that are not valid UTF-8 are an error, not a guess.
            using var reader = new StreamReader(stream, new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            return new PickedFile(file.Name, await reader.ReadToEndAsync(), null);
        }
        catch (DecoderFallbackException)
        {
            return new PickedFile(file.Name, null, "the file is not valid UTF-8 text.");
        }
        catch (Exception ex)
        {
            return new PickedFile(file.Name, null, ex.Message);
        }
    }
}
