using System.Text.Json;
using System.Text.Json.Serialization;
using MelvorMods;

namespace AutoFarm;

/// <summary>How a plot chooses what to plant next.</summary>
public enum Strategy { Default, Fixed, Value, ValuePerHour, LowestStock, Xp, Fastest, Off }

public sealed class PlotRule
{
    [JsonConverter(typeof(JsonStringEnumConverter))] public Strategy Strategy { get; set; } = Strategy.Default;
    /// <summary>Recipe LocalId, used when Strategy is Fixed.</summary>
    public string RecipeId { get; set; } = "";
}

/// <summary>The on/off options and the default plant rule live in the loader's settings (shown in the Mods window); this keeps the rest: the compost pick and each plot's rule.</summary>
internal sealed class Settings
{
    // ---- loader settings (IModSettings)
    [JsonIgnore] public IModSettings? Opt { get; set; }
    [JsonIgnore] public bool Enabled { get => Opt?.GetBool("enabled") ?? false; set => Opt?.SetBool("enabled", value); }
    [JsonIgnore] public bool Harvest => Opt?.GetBool("harvest") ?? true;
    [JsonIgnore] public bool Replant => Opt?.GetBool("replant") ?? true;
    [JsonIgnore] public bool Water => Opt?.GetBool("water") ?? true;
    [JsonIgnore] public bool Compost => Opt?.GetBool("compost") ?? false;
    /// <summary>Buys the next plot as soon as the game says it can be bought. Spends gold, so off until you switch it on.</summary>
    [JsonIgnore] public bool BuyPlots => Opt?.GetBool("buy") ?? false;
    [JsonIgnore] public Strategy Default => Choices[Math.Clamp(Opt?.GetChoice("default") ?? 0, 0, Choices.Length - 1)].S;
    /// <summary>The strategies a global default may name (a real choice, not "same as default" or "a seed I pick").</summary>
    public static readonly (Strategy S, string Label, string Hint)[] Choices = Strategies.All.Where(a => a.S is not (Strategy.Default or Strategy.Fixed)).ToArray();

    /// <summary>Declare the options (the loader draws them in the Mods window) and pick up values from the old settings.json once.</summary>
    public void Declare(IModSettings o)
    {
        Opt = o;
        o.Toggle("enabled", "Auto-farm", "Harvests, waters, composts and replants your plots for you while this is on.", false);
        o.Toggle("harvest", "Harvest", "Harvest plots as soon as they are ready (skipped when the bank is almost full).", true);
        o.Toggle("replant", "Replant", "Plant a new crop in an empty plot, chosen by the plot's seed rule.", true);
        o.Toggle("water", "Water", "Water growing plots whenever the game allows it.", true);
        o.Toggle("compost", "Compost", "Put the compost you pick (in the Auto Farm window) on a plot just before planting it, if you have some.", false);
        o.Toggle("buy", "Buy plots", "Buy the next plot as soon as you can afford it. This spends gold with no limit.", false);
        o.Choice("default", "Plant by default", "What a plot plants when it has no rule of its own. Each plot can override this in the Auto Farm window.",
            Choices.Select(c => c.Label).ToArray(), Array.FindIndex(Choices, c => c.S == Strategy.Value), Choices.Select(c => c.Hint).ToArray());
        if (LegacyEnabled is bool e) o.SetBool("enabled", e);
        if (LegacyHarvest is bool h) o.SetBool("harvest", h);
        if (LegacyReplant is bool r) o.SetBool("replant", r);
        if (LegacyWater is bool w) o.SetBool("water", w);
        if (LegacyCompost is bool c) o.SetBool("compost", c);
        if (LegacyBuy is bool b) o.SetBool("buy", b);
        if (LegacyDefault is Strategy d) { int i = Array.FindIndex(Choices, x => x.S == d); if (i >= 0) o.SetNumber("default", i); }
        bool had = LegacyEnabled != null || LegacyHarvest != null || LegacyReplant != null || LegacyWater != null || LegacyCompost != null || LegacyBuy != null || LegacyDefault != null;
        LegacyEnabled = LegacyHarvest = LegacyReplant = LegacyWater = LegacyCompost = LegacyBuy = null; LegacyDefault = null;
        if (had) Save(_ => { });
    }

    // old settings.json keys, read once by Declare and then dropped from the file
    [JsonPropertyName("Enabled"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyEnabled { get; set; }
    [JsonPropertyName("Harvest"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyHarvest { get; set; }
    [JsonPropertyName("Replant"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyReplant { get; set; }
    [JsonPropertyName("Water"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyWater { get; set; }
    [JsonPropertyName("Compost"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyCompost { get; set; }
    [JsonPropertyName("BuyPlots"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? LegacyBuy { get; set; }
    [JsonPropertyName("Default"), JsonConverter(typeof(JsonStringEnumConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Strategy? LegacyDefault { get; set; }

    /// <summary>Full item id of the compost to use.</summary>
    public string CompostId { get; set; } = "";
    /// <summary>Plot LocalId to its rule. A plot with no entry follows Default.</summary>
    public Dictionary<string, PlotRule> Plots { get; set; } = new();

    [JsonIgnore] private string _path = "";

    public static Settings Load(string dir, Action<string> warn)
    {
        var p = Path.Combine(dir, "settings.json"); Settings? s = null;
        try { if (File.Exists(p)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)); }
        catch (Exception ex) { warn("could not read settings.json, starting fresh: " + ex.Message); }
        s ??= new Settings(); s._path = p;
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
