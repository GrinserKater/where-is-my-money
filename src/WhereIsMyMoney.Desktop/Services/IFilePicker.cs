namespace WhereIsMyMoney.Desktop.Services;

/// <summary>A file the user has chosen: its name and its text, or the reason why it could not be read.</summary>
public sealed record PickedFile(string Name, string? Text, string? ReadError);

/// <summary>Lets the user choose a file; kept apart from the window so that the view models can be tested.</summary>
public interface IFilePicker
{
    /// <summary>Asks for a JSON file and reads it as UTF-8; null when the user cancels.</summary>
    Task<PickedFile?> PickJsonFileAsync();

    /// <summary>Asks for the database of Debit&amp;Credit (the live one or a backup) and returns its path; null when the user cancels. The file is not read.</summary>
    Task<string?> PickDebitAndCreditDatabaseAsync();
}
