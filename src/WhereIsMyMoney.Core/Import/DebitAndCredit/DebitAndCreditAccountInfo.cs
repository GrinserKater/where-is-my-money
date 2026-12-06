namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>An account of Debit&amp;Credit as the preview shows it. <paramref name="Id"/> is its UUID there.</summary>
public sealed record DebitAndCreditAccountInfo(string Id, string Name, string CurrencyCode, bool IsHidden);
