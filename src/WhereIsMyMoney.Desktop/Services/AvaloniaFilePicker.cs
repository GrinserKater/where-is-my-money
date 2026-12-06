using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WhereIsMyMoney.Desktop.Services;

/// <summary>The system dialog for choosing a file, shown over the main window.</summary>
public sealed class AvaloniaFilePicker : IFilePicker
{
    /// <summary>The window the dialog belongs to; set once the window exists.</summary>
    public TopLevel? Owner { get; set; }

    /// <summary>The database of Debit&amp;Credit, its backups, and every other file for a database that has another name.</summary>
    public static IReadOnlyList<FilePickerFileType> DebitAndCreditFileTypes { get; } =
    [
        new FilePickerFileType("Debit&Credit database or backup") { Patterns = ["*.sqlite", "*.dcbackup"] },
        FilePickerFileTypes.All,
    ];

    public async Task<string?> PickDebitAndCreditDatabaseAsync()
    {
        if (Owner?.StorageProvider is not { CanOpen: true } storage)
            return null;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title          = "Choose the database of Debit&Credit",
            AllowMultiple  = false,
            FileTypeFilter = DebitAndCreditFileTypes,
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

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
