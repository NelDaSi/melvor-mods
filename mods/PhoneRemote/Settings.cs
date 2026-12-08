using System.Text.Json;

namespace PhoneRemote;

internal sealed class Settings
{
    public string Ip { get; set; } = "";
    public int Port { get; set; } = 48731;
    public bool Controls { get; set; }
    public bool AutoStart { get; set; }
    public HashSet<string> Sessions { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore] public string Path { get; set; } = "";
    public static Settings Load(string dir)
    {
        var p = System.IO.Path.Combine(dir, "settings.json"); Settings? s = null;
        try { if (File.Exists(p)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)); } catch { }
        s ??= new Settings(); s.Path = p; return s;
    }
    public void Save() { try { File.WriteAllText(Path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); } catch { } }
}
