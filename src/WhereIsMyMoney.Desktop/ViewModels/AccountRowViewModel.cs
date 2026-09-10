namespace WhereIsMyMoney.Desktop.ViewModels;

public class AccountRowViewModel : ViewModelBase
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string CurrencyCode { get; init; }
    public required decimal Balance { get; init; }
    public string? Color { get; init; }
    public string? Icon { get; init; }
    public bool IsHidden { get; init; }
}
