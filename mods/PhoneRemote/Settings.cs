using System.Text.Json;
using MelvorMods;

namespace PhoneRemote;

internal sealed class Settings
{
    public string Ip { get; set; } = "";
    // ---- loader settings (IModSettings), shown in the Mods window
    [System.Text.Json.Serialization.JsonIgnore] public IModSettings? Opt { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public int Port => (int)(Opt?.GetNumber("port") ?? 48731);
    [System.Text.Json.Serialization.JsonIgnore] public bool Controls => Opt?.GetBool("controls") ?? false;
    [System.Text.Json.Serialization.JsonIgnore] public bool AutoStart => Opt?.GetBool("auto") ?? false;
    [System.Text.Json.Serialization.JsonIgnore] public bool Https => Opt?.GetBool("https") ?? true;

    /// <summary>Declare the options and pick up values from the old settings.json once.</summary>
    public void Declare(IModSettings o)
    {
        Opt = o;
        o.Toggle("controls", "Allow phone controls", "Without it the phone only watches. With it, a paired phone can start, pause and change the queue.", false);
        o.Toggle("auto", "Turn on when the game starts", "Start the phone server by itself. Phones you have paired stay paired.", false);
        o.Toggle("https", "HTTPS on the Tailscale address", "Serves the page over HTTPS with a certificate from Tailscale. Needed for alerts and for the app to open when the computer is off. Turn on HTTPS certificates for your tailnet in the Tailscale admin console first. Without a certificate the page stays on plain http.", true);
        o.Number("port", "Port", "The port the phone page is served on. A change applies the next time the server starts.", 48731, 1024, 65535, 1);
        bool had = LegacyControls != null || LegacyAutoStart != null || LegacyPort != null;
        if (LegacyControls is bool c) o.SetBool("controls", c);
        if (LegacyAutoStart is bool a) o.SetBool("auto", a);
        if (LegacyPort is int p) o.SetNumber("port", p);
        LegacyControls = LegacyAutoStart = null; LegacyPort = null;
        if (had) Save();
    }

    // old settings.json keys, read once by Declare and then dropped from the file
    [System.Text.Json.Serialization.JsonPropertyName("Controls"), System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyControls { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("AutoStart"), System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyAutoStart { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("Port"), System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? LegacyPort { get; set; }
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
