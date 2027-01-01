using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using WhereIsMyMoney.Shared.Results;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Services;

/// <summary>
/// Keeps the prompt for an AI in a file of the private storage of the app, as the user wrote it (UTF-8, the line breaks as they were typed).
/// The file is always read when the screen of the prompt opens, so a change is there the next time. A text is written to a temporary file that
/// then replaces the kept one, so that an app that is stopped in the middle of a write leaves the kept prompt whole.
/// </summary>
internal sealed class FilePromptStore(string path) : IPromptStore
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public async Task<Result<string>> LoadAsync()
    {
        try
        {
            return File.Exists(path)
                ? Result<string>.Success(await File.ReadAllTextAsync(path, Utf8))
                : Result<string>.Success(string.Empty);
        }
        catch (Exception ex)
        {
            return Result<string>.Failure(ex);
        }
    }

    public async Task<Result> SaveAsync(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            await File.WriteAllTextAsync(temporary, text, Utf8);
            File.Move(temporary, path, overwrite: true);
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Result.Failure(ex);
        }
    }
}
