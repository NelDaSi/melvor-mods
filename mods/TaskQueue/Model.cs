using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskQueue;

public enum RuleType { OwnAtLeast, Gain, LevelReach, Minutes, Forever, ItemAtLeast, Kills }

public enum EntryState { Pending, Running, Done, Failed, Skipped }

/// <summary>Optional "only do this if…" check evaluated when the entry's turn comes. If not met the entry is skipped.</summary>
public enum WhenType { Always, ProductBelow, ProductAtLeast, LevelBelow, LevelAtLeast, ItemBelow, ItemAtLeast }

public sealed class QueueEntry
{
    public string Skill { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string TargetName { get; set; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter))] public RuleType Rule { get; set; } = RuleType.Gain;
    public int Value { get; set; } = 100;
    [JsonConverter(typeof(JsonStringEnumConverter))] public WhenType When { get; set; } = WhenType.Always;
    public int WhenValue { get; set; }
    /// <summary>Full id + display name of the picked item, used by ItemBelow/ItemAtLeast conditions and the ItemAtLeast rule.</summary>
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter))] public EntryState State { get; set; } = EntryState.Pending;
    public string Note { get; set; } = "";

    public string DescribeWhen(string? productName) => When switch
    {
        WhenType.ProductBelow => $"only if you own < {WhenValue:N0}{(productName == null ? "" : " " + productName)}",
        WhenType.ProductAtLeast => $"only if you own ≥ {WhenValue:N0}{(productName == null ? "" : " " + productName)}",
        WhenType.ItemBelow => $"only if you own < {WhenValue:N0} {ItemName}",
        WhenType.ItemAtLeast => $"only if you own ≥ {WhenValue:N0} {ItemName}",
        WhenType.LevelBelow => $"only if {Skill} level < {WhenValue}",
        WhenType.LevelAtLeast => $"only if {Skill} level ≥ {WhenValue}",
        _ => "",
    };

    public string Describe(string? productName) => Rule switch
    {
        RuleType.OwnAtLeast => $"until you own {Value:N0}{(productName == null ? "" : " " + productName)}",
        RuleType.Gain => $"gain {Value:N0}{(productName == null ? "" : " " + productName)}",
        RuleType.ItemAtLeast => $"until you own {Value:N0} {ItemName}",
        RuleType.LevelReach => $"until {Skill} level {Value}",
        RuleType.Minutes => $"for {Value} min",
        RuleType.Kills => $"kill {Value:N0}",
        _ => "until stopped",
    };
}

/// <summary>"When you own fewer than Below of the watched item, do Target until you own RefillTo of it, then carry on with the queue."</summary>
public sealed class Interrupt
{
    public bool Enabled { get; set; } = true;
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    public int Below { get; set; } = 100;
    public int RefillTo { get; set; } = 200;
    public string Skill { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string TargetName { get; set; } = "";
    public string Note { get; set; } = "";
    public string Describe() => $"if you own < {Below:N0} {ItemName}: {Skill} {TargetName} until {RefillTo:N0}";
}

public sealed class QueueFile
{
    public List<Interrupt> Interrupts { get; set; } = new();
    public List<QueueEntry> Entries { get; set; } = new();
    public bool Loop { get; set; }
}

internal sealed class QueueModel
{
    private readonly string _path;
    public List<QueueEntry> Entries { get; private set; } = new();
    public bool Loop { get; set; }
    public List<Interrupt> Interrupts { get; private set; } = new();
    public event Action? Changed;

    public QueueModel(string dataDir) { _path = Path.Combine(dataDir, "queue.json"); }

    public void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var f = JsonSerializer.Deserialize<QueueFile>(File.ReadAllText(_path)); Entries = f?.Entries ?? new(); Loop = f?.Loop ?? false; Interrupts = f?.Interrupts ?? new();
            foreach (var e in Entries.Where(e => e.State == EntryState.Running)) e.State = EntryState.Pending; // a run never survives a restart
        }
        catch { Entries = new(); }
    }

    public void Save()
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(new QueueFile { Entries = Entries, Loop = Loop, Interrupts = Interrupts }, new JsonSerializerOptions { WriteIndented = true })); }
        catch { }
    }

    public void AddInterrupt(Interrupt i) { Interrupts.Add(i); Touch(); }
    public void RemoveInterrupt(Interrupt i) { Interrupts.Remove(i); Touch(); }
    public void Touch() { Save(); Changed?.Invoke(); }
    public void Add(QueueEntry e) { Entries.Add(e); Touch(); }
    public void Remove(QueueEntry e) { Entries.Remove(e); Touch(); }
    public void Move(QueueEntry e, int delta)
    {
        int i = Entries.IndexOf(e), j = i + delta;
        if (i < 0 || j < 0 || j >= Entries.Count) return;
        (Entries[i], Entries[j]) = (Entries[j], Entries[i]); Touch();
    }
    public void ClearFinished() { Entries.RemoveAll(e => e.State is EntryState.Done or EntryState.Failed or EntryState.Skipped); Touch(); }
    public void ResetAll() { foreach (var e in Entries) { e.State = EntryState.Pending; e.Note = ""; } Touch(); }
}
