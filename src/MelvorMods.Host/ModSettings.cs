using System.Text.Json;

namespace MelvorMods.Host;

internal sealed record SettingDef(string Key, string Title, string Description, bool IsToggle, double Default, double Min, double Max, double Step, string Suffix, string[]? Options = null, string[]? Hints = null);

/// <summary>One mod's options and their saved values (settings/&lt;mod&gt;.json). The values outlive a mod reload; the declarations are made again by the mod each time it starts.</summary>
internal sealed class ModSettings : IModSettings
{
    private readonly string _file;
    private readonly FileLog _log;
    private readonly Dictionary<string, double> _values = new();
    private readonly List<SettingDef> _defs = new();

    public ModSettings(string file, FileLog log)
    {
        _file = file; _log = log;
        try { if (File.Exists(file)) foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(file)) ?? new()) _values[kv.Key] = kv.Value; }
        catch (Exception ex) { log.Error("settings file unreadable, using defaults: " + file, ex); }
    }

    public IReadOnlyList<SettingDef> Defs => _defs;
    public void ClearDefs() => _defs.Clear();

    private void Declare(SettingDef d) { _defs.RemoveAll(x => x.Key == d.Key); _defs.Add(d); }
    public void Toggle(string key, string title, string description, bool defaultValue) => Declare(new(key, title, description, true, defaultValue ? 1 : 0, 0, 1, 1, ""));
    public void Number(string key, string title, string description, double defaultValue, double min, double max, double step = 1, string suffix = "") => Declare(new(key, title, description, false, defaultValue, min, max, step, suffix));

    public void Choice(string key, string title, string description, string[] options, int defaultIndex, string[]? hints = null)
        => Declare(new(key, title, description, false, defaultIndex, 0, Math.Max(0, options.Length - 1), 1, "", options, hints));

    private SettingDef? Def(string key) => _defs.FirstOrDefault(d => d.Key == key);
    public double Get(string key) => _values.TryGetValue(key, out var v) ? v : Def(key)?.Default ?? 0;
    public bool GetBool(string key) => Get(key) >= 0.5;
    public double GetNumber(string key) => Get(key);
    public int GetChoice(string key) => (int)Math.Round(Get(key));
    public void SetBool(string key, bool value) => SetNumber(key, value ? 1 : 0);
    public void SetNumber(string key, double value) { if (Def(key) is { } d) Set(d, value); }
    public bool IsDefault(SettingDef d) => Math.Abs(Get(d.Key) - d.Default) < 1e-9;

    public void Set(SettingDef d, double v)
    {
        v = Math.Clamp(d.Step > 0 ? Math.Round(v / d.Step) * d.Step : v, d.Min, d.Max);
        if (Math.Abs(v - d.Default) < 1e-9) _values.Remove(d.Key); else _values[d.Key] = v;
        Save();
    }
    public void Reset(SettingDef d) => Set(d, d.Default);
    public void ResetAll() { foreach (var d in _defs) _values.Remove(d.Key); Save(); }

    private void Save()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(_file)!); File.WriteAllText(_file, JsonSerializer.Serialize(_values, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { _log.Error("could not save settings " + _file, ex); }
    }
}

/// <summary>The settings of every mod, by mod id.</summary>
internal sealed class SettingsStore
{
    private readonly string _dir; private readonly FileLog _log;
    private readonly Dictionary<string, ModSettings> _by = new();
    public SettingsStore(string home, FileLog log) { _dir = Path.Combine(home, "settings"); _log = log; }
    public ModSettings For(string modId) => _by.TryGetValue(modId, out var s) ? s : _by[modId] = new ModSettings(Path.Combine(_dir, modId + ".json"), _log);
    public ModSettings? Find(string modId) => _by.GetValueOrDefault(modId);
}
