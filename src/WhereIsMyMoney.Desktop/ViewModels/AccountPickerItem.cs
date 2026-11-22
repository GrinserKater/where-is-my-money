namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>An account offered as the source or the target of a transfer.</summary>
public sealed record AccountPickerItem(Guid Id, string Name, string CurrencyCode, bool IsArchived = false)
{
    public override string ToString() => IsArchived ? $"{Name} — {CurrencyCode} (archived)" : $"{Name} — {CurrencyCode}";
}
