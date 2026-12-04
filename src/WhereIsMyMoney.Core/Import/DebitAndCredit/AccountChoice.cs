namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>What an account of Debit&amp;Credit becomes: a new account of WIMM, or an existing one that takes its transactions.</summary>
public sealed record AccountChoice
{
    /// <summary>The account to put the transactions into; null when a new account is to be created.</summary>
    public Guid? ExistingAccountId { get; private init; }

    public bool IsNew => ExistingAccountId is null;

    public static readonly AccountChoice CreateNew = new();

    public static AccountChoice AssignTo(Guid accountId) => new() { ExistingAccountId = accountId };
}
