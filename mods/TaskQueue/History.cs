using System.Text.Json;

namespace TaskQueue;

/// <summary>One finished (or failed / skipped) run of a step: what it was, how long it took and what it brought in.</summary>
public sealed class HistoryItem
{
    public DateTime At { get; set; }
    public string Skill { get; set; } = "";
    public string Target { get; set; } = "";
    /// <summary>Done, Failed, Skipped, Stopped (paused or removed while it ran).</summary>
    public string Outcome { get; set; } = "";
    public string Note { get; set; } = "";
    public double Ms { get; set; }
    public double Xp { get; set; }
    public int Items { get; set; }
    public string Product { get; set; } = "";

    public string PerHour()
    {
        if (Ms < 60000) return "";
        double h = Ms / 3600000.0; var parts = new List<string>();
        if (Xp > 0) parts.Add($"{Xp / h:N0} XP/h");
        if (Items > 0) parts.Add($"{Items / h:N0} {Product}/h");
        return string.Join(" · ", parts);
    }
}

/// <summary>The last few hundred runs, kept in history.json.</summary>
internal sealed class History
{
    private const int Max = 300;
    private readonly string _path;
    public List<HistoryItem> Items { get; private set; } = new();
    public event Action? Changed;

    public History(string dataDir)
    {
        _path = Path.Combine(dataDir, "history.json");
        try { if (File.Exists(_path)) Items = JsonSerializer.Deserialize<List<HistoryItem>>(File.ReadAllText(_path)) ?? new(); } catch (Exception ex) { Diag.Swallowed("History.Load", ex); }
    }

    public void Add(HistoryItem h)
    {
        Items.Add(h); if (Items.Count > Max) Items.RemoveRange(0, Items.Count - Max);
        Save(); Changed?.Invoke();
    }

    public void Clear() { Items.Clear(); Save(); Changed?.Invoke(); }

    private void Save() { try { File.WriteAllText(_path, JsonSerializer.Serialize(Items)); } catch (Exception ex) { Diag.Swallowed("History.Save", ex); } }

    /// <summary>Totals for today (local time): runs, time, XP.</summary>
    public (int Runs, double Ms, double Xp) Today()
    {
        var today = DateTime.Now.Date; var t = Items.Where(i => i.At.Date == today).ToList();
        return (t.Count, t.Sum(i => i.Ms), t.Sum(i => Math.Max(0, i.Xp)));
    }
}
