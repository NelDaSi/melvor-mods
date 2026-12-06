using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace TaskQueue;

/// <summary>Named queues kept in saved-queues.json, plus share codes ("TQ1:" + base64 of gzipped JSON).</summary>
internal sealed class SavedQueues
{
    private const string Prefix = "TQ1:";
    private const int MaxEntries = 500, MaxBytes = 1_000_000;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private readonly string _path;
    private readonly QueueModel _model;
    public Dictionary<string, QueueFile> Items { get; private set; } = new();

    public SavedQueues(string dataDir, QueueModel model)
    {
        _path = Path.Combine(dataDir, "saved-queues.json"); _model = model;
        try { if (File.Exists(_path)) Items = JsonSerializer.Deserialize<Dictionary<string, QueueFile>>(File.ReadAllText(_path)) ?? new(); } catch { Items = new(); }
    }

    public IEnumerable<string> Names => Items.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

    private void Write() { try { File.WriteAllText(_path, JsonSerializer.Serialize(Items, new JsonSerializerOptions { WriteIndented = true })); } catch { } }

    /// <summary>A copy of the live queue without run state, so it can be stored or shared.</summary>
    private QueueFile Snapshot()
    {
        var copy = JsonSerializer.Deserialize<QueueFile>(JsonSerializer.Serialize(new QueueFile { Entries = _model.Entries, Loop = _model.Loop, Interrupts = _model.Interrupts }))!;
        foreach (var e in copy.Entries) { e.State = EntryState.Pending; e.Note = ""; e.RunBase = 0; e.RunKills = 0; e.RunElapsedMs = 0; }
        foreach (var i in copy.Interrupts) i.Note = "";
        return copy;
    }

    public void Save(string name) { Items[name.Trim()] = Snapshot(); Write(); }
    public void Delete(string name) { Items.Remove(name); Write(); }

    /// <summary>Replace the live queue with a saved one. The caller stops the runner first.</summary>
    public bool Load(string name)
    {
        if (!Items.TryGetValue(name, out var f)) return false;
        var copy = JsonSerializer.Deserialize<QueueFile>(JsonSerializer.Serialize(f))!;
        _model.Replace(copy); return true;
    }

    public string ExportCode() => Encode(Snapshot());

    /// <summary>Share code of just these steps (fresh state), in the same format as a whole queue.</summary>
    public static string EncodeSteps(IEnumerable<QueueEntry> steps)
    {
        var f = JsonSerializer.Deserialize<QueueFile>(JsonSerializer.Serialize(new QueueFile { Entries = steps.ToList() }))!;
        foreach (var e in f.Entries) { e.State = EntryState.Pending; e.Note = ""; e.RunBase = 0; e.RunKills = 0; e.RunElapsedMs = 0; }
        return Encode(f);
    }

    private static string Encode(QueueFile f)
    {
        var raw = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(f, Json));
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize, true)) gz.Write(raw);
        return Prefix + Convert.ToBase64String(ms.ToArray());
    }

    /// <summary>Parse a share code. Returns null and a reason when it is not a usable code.</summary>
    public static QueueFile? Parse(string code, out string why)
    {
        why = ""; code = code.Trim();
        if (!code.StartsWith(Prefix, StringComparison.Ordinal)) { why = code.StartsWith("AQ", StringComparison.Ordinal) ? "That is an Action Queue code; this mod reads TQ1: codes." : "Not a Task Queue share code (it starts with TQ1:)."; return null; }
        try
        {
            var bytes = Convert.FromBase64String(code[Prefix.Length..]);
            using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
            using var outMs = new MemoryStream(); var buf = new byte[8192]; int n;
            while ((n = gz.Read(buf)) > 0) { outMs.Write(buf, 0, n); if (outMs.Length > MaxBytes) { why = "The code is too large."; return null; } }
            var f = JsonSerializer.Deserialize<QueueFile>(Encoding.UTF8.GetString(outMs.ToArray()));
            if (f == null || f.Entries.Count > MaxEntries || f.Interrupts.Count > 100) { why = "The code is empty or too large."; return null; }
            foreach (var e in f.Entries) { e.State = EntryState.Pending; e.Note = ""; if (e.Extra.Count > 3) e.Extra = e.Extra.Take(3).ToList(); }
            return f;
        }
        catch { why = "The code is damaged or from a newer version."; return null; }
    }

    public bool Import(string code, string name, out string why)
    {
        var f = Parse(code, out why); if (f == null) return false;
        Items[name.Trim()] = f; Write(); return true;
    }
}
