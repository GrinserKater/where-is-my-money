using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Services;

/// <summary>The system dialog for choosing a file (the one of the phone: it needs no permission), over the app.</summary>
internal sealed class AvaloniaFilePicker(Func<TopLevel?> owner) : IFilePicker
{
    public async Task<PickedFile?> PickJsonFileAsync(int maxBytes)
    {
        if (owner()?.StorageProvider is not { CanOpen: true } storage)
            return new PickedFile(null, "the file chooser is not available.");

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title         = "Import transactions from JSON",
            AllowMultiple = false,
            // A JSON file often comes from a download with another type than the JSON one, so every file can be chosen.
            FileTypeFilter =
            [
                new FilePickerFileType("JSON files") { Patterns = ["*.json"], MimeTypes = ["application/json"] },
                FilePickerFileTypes.All,
            ],
        });
        if (files.Count == 0)
            return null;

        try
        {
            var file  = files[0];
            var props = await file.GetBasicPropertiesAsync();
            if (props.Size is { } size && size > (ulong)maxBytes)
                return new PickedFile(null, IsTooLarge: true);

            // Read at most one byte more than the limit: a file that is larger is not read to its end.
            await using var stream = await file.OpenReadAsync();
            using var bytes        = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
            {
                bytes.Write(buffer, 0, read);
                if (bytes.Length > maxBytes)
                    return new PickedFile(null, IsTooLarge: true);
            }

            // A byte mark at the start is recognised; bytes that are not valid UTF-8 are an error, not a guess.
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes.GetBuffer(), 0, (int)bytes.Length);
            return new PickedFile(text.TrimStart('\uFEFF'));
        }
        catch (DecoderFallbackException)
        {
            return new PickedFile(null, "the file is not valid UTF-8 text.");
        }
        catch (Exception ex)
        {
            return new PickedFile(null, ex.Message);
        }
    }
}
