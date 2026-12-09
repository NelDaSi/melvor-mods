using System.Text.Json;

namespace TaskQueue;

/// <summary>Learned speed per target (milliseconds per item / per kill), used for time-left estimates. Kept in pace.json.</summary>
internal sealed class Pace
{
    private readonly string _path;
    private Dictionary<string, double> _rates = new();
    private bool _dirty;
    private ulong _lastSave;

    public Pace(string dataDir)
    {
        _path = Path.Combine(dataDir, "pace.json");
        try { if (File.Exists(_path)) _rates = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(_path)) ?? new(); } catch { _rates = new(); }
    }

    public static string Key(string skill, string id, string unit) => $"{skill}/{id}/{unit}";
    public double? Get(string key) => _rates.TryGetValue(key, out var v) && v > 0 ? v : null;

    public void Learn(string key, double msPerUnit)
    {
        if (msPerUnit <= 0 || double.IsNaN(msPerUnit) || double.IsInfinity(msPerUnit)) return;
        _rates[key] = _rates.TryGetValue(key, out var old) && old > 0 ? old * 0.5 + msPerUnit * 0.5 : msPerUnit;
        _dirty = true;
        if (Godot.Time.GetTicksMsec() - _lastSave > 60000) Save();
    }

    public void Save()
    {
        if (!_dirty) return;
        try { File.WriteAllText(_path, JsonSerializer.Serialize(_rates)); _dirty = false; _lastSave = Godot.Time.GetTicksMsec(); } catch (Exception ex) { Diag.Swallowed("Pace.Save", ex); }
    }

    public static string Format(double ms)
    {
        if (ms < 60000) return "<1m";
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{(int)t.TotalMinutes}m";
    }
}
