namespace WhereIsMyMoney.Persistence.Entities;

public class CurrencyEntity
{
    public static readonly CurrencyEntity Empty = new();

    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Symbol { get; set; }
}
