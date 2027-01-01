using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.ViewModels.Tests;

/// <summary>A prompt kept in memory, as a file would keep it; it can fail, and it can hold a save until the test lets it go.</summary>
internal sealed class FakePromptStore : IPromptStore
{
    public string Stored { get; set; } = string.Empty;
    public bool LoadFails { get; set; }
    public bool SaveFails { get; set; }
    public List<string> Saves { get; } = [];

    /// <summary>While it is set, a save waits until the test completes it.</summary>
    public TaskCompletionSource? SaveGate { get; set; }

    public Task<Result<string>> LoadAsync() => Task.FromResult(LoadFails ? Result<string>.Failure(Failure.Error) : Result<string>.Success(Stored));

    public async Task<Result> SaveAsync(string text)
    {
        if (SaveGate is { } gate)
            await gate.Task;
        if (SaveFails)
            return Result.Failure(Failure.Error);

        Saves.Add(text);
        Stored = text;
        return Result.Success();
    }
}

internal sealed class FakeFilePicker : IFilePicker
{
    /// <summary>What the user chooses; null when the user cancels.</summary>
    public PickedFile? Next { get; set; }
    public List<int> Requests { get; } = [];

    public Task<PickedFile?> PickJsonFileAsync(int maxBytes)
    {
        Requests.Add(maxBytes);
        return Task.FromResult(Next);
    }
}
