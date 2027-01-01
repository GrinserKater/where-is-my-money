using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// Where the prompt for an AI is kept between two runs of the app. The prompt is the user's own text: the app does not write one. The app
/// decides where it is kept; the view models only read it and write it.
/// </summary>
public interface IPromptStore
{
    /// <summary>The kept prompt; an empty text when none was kept yet. A failure means that a prompt that is kept could not be read.</summary>
    Task<Result<string>> LoadAsync();

    /// <summary>Keeps the prompt (it replaces the one that was kept).</summary>
    Task<Result> SaveAsync(string text);
}
