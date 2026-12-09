using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoFarm;

/// <summary>How a plot chooses what to plant next.</summary>
public enum Strategy { Default, Fixed, Value, ValuePerHour, LowestStock, Xp, Fastest, Off }

public sealed class PlotRule
{
    [JsonConverter(typeof(JsonStringEnumConverter))] public Strategy Strategy { get; set; } = Strategy.Default;
    /// <summary>Recipe LocalId, used when Strategy is Fixed.</summary>
    public string RecipeId { get; set; } = "";
}

internal sealed class Settings
{
    public bool Enabled { get; set; }
    public bool Harvest { get; set; } = true;
    public bool Replant { get; set; } = true;
    public bool Water { get; set; } = true;
    public bool Compost { get; set; }
    /// <summary>Full item id of the compost to use.</summary>
    public string CompostId { get; set; } = "";
    /// <summary>Buys the next plot as soon as the game says it can be bought. Spends gold, so off until you switch it on.</summary>
    public bool BuyPlots { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))] public Strategy Default { get; set; } = Strategy.Value;
    /// <summary>Plot LocalId to its rule. A plot with no entry follows Default.</summary>
    public Dictionary<string, PlotRule> Plots { get; set; } = new();

    [JsonIgnore] private string _path = "";

    public static Settings Load(string dir, Action<string> warn)
    {
        var p = Path.Combine(dir, "settings.json"); Settings? s = null;
        try { if (File.Exists(p)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)); }
        catch (Exception ex) { warn("could not read settings.json, starting fresh: " + ex.Message); }
        s ??= new Settings(); s._path = p;
        if (s.Default is Strategy.Default or Strategy.Fixed) s.Default = Strategy.Value;   // a global default must name a real choice
        return s;
    }

    public PlotRule RuleFor(string plotId) => Plots.TryGetValue(plotId, out var r) ? r : new PlotRule();
    public PlotRule EnsureRule(string plotId) { if (!Plots.TryGetValue(plotId, out var r)) Plots[plotId] = r = new PlotRule(); return r; }

    public void Save(Action<string> warn)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(_path)!); File.WriteAllText(_path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { warn("could not save settings.json: " + ex.Message); }
    }
}
