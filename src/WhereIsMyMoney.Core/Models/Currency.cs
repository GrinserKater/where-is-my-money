namespace WhereIsMyMoney.Core.Models;

public record Currency
{
    public static readonly Currency Empty = new();

    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Symbol { get; init; }

    public override string ToString() => $"{Name} — {Code}";
}
