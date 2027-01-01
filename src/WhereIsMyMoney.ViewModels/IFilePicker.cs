namespace WhereIsMyMoney.ViewModels;

/// <summary>A file the user has chosen: its text, or the reason why it could not be read, or that it is too large.</summary>
public sealed record PickedFile(string? Text, string? ReadError = null, bool IsTooLarge = false);

/// <summary>Lets the user choose a file; kept apart from the UI so that the view models can be tested.</summary>
public interface IFilePicker
{
    /// <summary>
    /// Asks for a JSON file and reads it as UTF-8, unless it is larger than <paramref name="maxBytes"/> (it is not read then); null when the
    /// user cancels.
    /// </summary>
    Task<PickedFile?> PickJsonFileAsync(int maxBytes);
}
