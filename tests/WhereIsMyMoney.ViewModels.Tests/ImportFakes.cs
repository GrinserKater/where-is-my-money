using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import;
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

/// <summary>An import agent that gives the plan the test has set, and keeps what it was asked.</summary>
internal sealed class FakeImportAgent : ITransactionImportAgent
{
    public ImportPlan Plan { get; set; } = new();
    public bool PrepareFails { get; set; }
    public bool ImportFails { get; set; }
    public List<(Guid AccountId, string Json)> Prepared { get; } = [];
    public List<ImportPlan> Imported { get; } = [];

    /// <summary>While it is set, a preparation waits until the test completes it.</summary>
    public TaskCompletionSource? PrepareGate { get; set; }

    /// <summary>While it is set, an import waits until the test completes it.</summary>
    public TaskCompletionSource? ImportGate { get; set; }

    public async Task<Result<ImportPlan>> PrepareAsync(Guid accountId, string json)
    {
        Prepared.Add((accountId, json));
        if (PrepareGate is { } gate)
            await gate.Task;
        return PrepareFails ? Result<ImportPlan>.Failure(Failure.Error) : Result<ImportPlan>.Success(Plan);
    }

    public async Task<Result<int>> ImportAsync(ImportPlan plan)
    {
        if (ImportGate is { } gate)
            await gate.Task;
        if (ImportFails)
            return Result<int>.Failure(Failure.Error);

        Imported.Add(plan);
        return Result<int>.Success(plan.Transactions.Count);
    }
}
