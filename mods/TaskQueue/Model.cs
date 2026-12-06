using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskQueue;

public enum RuleType { OwnAtLeast, Gain, LevelReach, Minutes, Forever }

public enum EntryState { Pending, Running, Done, Failed }

public sealed class QueueEntry
{
    public string Skill { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string TargetName { get; set; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter))] public RuleType Rule { get; set; } = RuleType.Gain;
    public int Value { get; set; } = 100;
    [JsonConverter(typeof(JsonStringEnumConverter))] public EntryState State { get; set; } = EntryState.Pending;
    public string Note { get; set; } = "";

    public string Describe(string? productName) => Rule switch
    {
        RuleType.OwnAtLeast => $"until you own {Value:N0}{(productName == null ? "" : " " + productName)}",
        RuleType.Gain => $"gain {Value:N0}{(productName == null ? "" : " " + productName)}",
        RuleType.LevelReach => $"until {Skill} level {Value}",
        RuleType.Minutes => $"for {Value} min",
        _ => "until stopped",
    };
}

public sealed class QueueFile
{
    public List<QueueEntry> Entries { get; set; } = new();
}

internal sealed class QueueModel
{
    private readonly string _path;
    public List<QueueEntry> Entries { get; private set; } = new();
    public event Action? Changed;

    public QueueModel(string dataDir) { _path = Path.Combine(dataDir, "queue.json"); }

    public void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            Entries = JsonSerializer.Deserialize<QueueFile>(File.ReadAllText(_path))?.Entries ?? new();
            foreach (var e in Entries.Where(e => e.State == EntryState.Running)) e.State = EntryState.Pending; // a run never survives a restart
        }
        catch { Entries = new(); }
    }

    public void Save()
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(new QueueFile { Entries = Entries }, new JsonSerializerOptions { WriteIndented = true })); }
        catch { }
    }

    public void Touch() { Save(); Changed?.Invoke(); }
    public void Add(QueueEntry e) { Entries.Add(e); Touch(); }
    public void Remove(QueueEntry e) { Entries.Remove(e); Touch(); }
    public void Move(QueueEntry e, int delta)
    {
        int i = Entries.IndexOf(e), j = i + delta;
        if (i < 0 || j < 0 || j >= Entries.Count) return;
        (Entries[i], Entries[j]) = (Entries[j], Entries[i]); Touch();
    }
    public void ClearFinished() { Entries.RemoveAll(e => e.State is EntryState.Done or EntryState.Failed); Touch(); }
    public void ResetAll() { foreach (var e in Entries) { e.State = EntryState.Pending; e.Note = ""; } Touch(); }
}
