using System.Text.Json;

namespace WhereIsMyMoney.Desktop.Services;

public class UiPreferences
{
    public HashSet<Guid> CollapsedGroupIds      { get; set; } = [];
    public bool          IsHiddenSectionExpanded   { get; set; }
    public bool          IsArchivedSectionExpanded { get; set; }
}

public class UiPreferencesStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WhereIsMyMoney",
        "ui-prefs.json");

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    public UiPreferences Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new UiPreferences();
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<UiPreferences>(json) ?? new UiPreferences();
        }
        catch
        {
            return new UiPreferences();
        }
    }

    public void Save(UiPreferences prefs)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(prefs, JsonOpts));
        }
        catch { /* best-effort */ }
    }
}
