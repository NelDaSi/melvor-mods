using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskQueue;

/// <summary>XpGain: gain N skill XP. GoldAtLeast: until you have N gold. Clock: until the clock says HH:MM (value = HHMM, e.g. 2330).</summary>
public enum RuleType { OwnAtLeast, Gain, LevelReach, Minutes, Forever, ItemAtLeast, Kills, Once, Knowledge, Nodes, KnowledgeGain, XpGain, GoldAtLeast, Clock }

public enum EntryState { Pending, Running, Done, Failed, Skipped }

/// <summary>Optional "only do this if…" check evaluated when the entry's turn comes. If not met the entry is skipped.</summary>
public enum WhenType { Always, ProductBelow, ProductAtLeast, LevelBelow, LevelAtLeast, ItemBelow, ItemAtLeast }

/// <summary>An extra "or until…" goal of a step. The step ends when its main rule or any of these is met.</summary>
public sealed class Goal
{
    [JsonConverter(typeof(JsonStringEnumConverter))] public RuleType Rule { get; set; } = RuleType.Gain;
    public int Value { get; set; } = 100;
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Describe(string? skill, string? productName) => QueueEntry.DescribeRule(Rule, Value, skill, productName, ItemName);
}

public sealed class QueueEntry
{
    public List<Goal> Extra { get; set; } = new();
    /// <summary>Steps that came from one plan share a group (shown as one card that opens up). Empty = a plain step.</summary>
    public string GroupId { get; set; } = "";
    public string GroupName { get; set; } = "";
    /// <summary>Group setting (kept on every member): "keep stocked" groups are not run in order; their steps run whenever their condition says they are needed.</summary>
    public bool GroupKeep { get; set; }
    /// <summary>Group setting: the group is switched off and is ignored by the runner.</summary>
    public bool GroupOff { get; set; }
    /// <summary>Group setting: how many times the group's steps run in order (0 or 1 = once, -1 = until stopped). GroupRound counts the rounds done.</summary>
    public int GroupRepeat { get; set; }
    public int GroupRound { get; set; }
    /// <summary>Set while the step was parked so a keep-stocked step could run; the saved progress is picked up again when it restarts.</summary>
    public bool Resume { get; set; }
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
    /// <summary>Combat steps only: switch to this loadout (LocalId + name) before the fight starts. Empty keeps what you wear.</summary>
    public string Loadout { get; set; } = "";
    public string LoadoutName { get; set; } = "";
    /// <summary>Saved progress of a running entry so it can carry on after a restart: item baseline, kills done, and ms spent.</summary>
    public int RunBase { get; set; }
    public int RunKills { get; set; }
    public double RunElapsedMs { get; set; }
    public double RunXpBase { get; set; }

    public bool IsKeep() => GroupId != "" && GroupKeep;
    public bool IsOff() => GroupId != "" && GroupOff;
    /// <summary>A step the runner works through in order (not in a keep-stocked group, not switched off).</summary>
    public bool IsOrdered() => !IsKeep() && !IsOff();

    public string DescribeWhen(string? productName) => When switch
    {
        WhenType.ProductBelow => $"only if you own fewer than {WhenValue:N0}{(productName == null ? "" : " " + productName)}",
        WhenType.ProductAtLeast => $"only if you own at least {WhenValue:N0}{(productName == null ? "" : " " + productName)}",
        WhenType.ItemBelow => $"only if you own fewer than {WhenValue:N0} {ItemName}",
        WhenType.ItemAtLeast => $"only if you own at least {WhenValue:N0} {ItemName}",
        WhenType.LevelBelow => $"only if {Skill} level is below {WhenValue}",
        WhenType.LevelAtLeast => $"only if {Skill} level is at least {WhenValue}",
        _ => "",
    };

    public static string DescribeRule(RuleType rule, int value, string? skill, string? productName, string itemName) => rule switch
    {
        RuleType.OwnAtLeast => $"until you own {value:N0}{(productName == null ? "" : " " + productName)}",
        RuleType.Gain => $"gain {value:N0}{(productName == null ? "" : " " + productName)}",
        RuleType.ItemAtLeast => $"until you own {value:N0} {itemName}",
        RuleType.LevelReach => $"until {skill} level {value}",
        RuleType.Minutes => $"for {value} min",
        RuleType.Kills => $"kill {value:N0}",
        RuleType.KnowledgeGain => $"gain {value:N0} knowledge",
        RuleType.Knowledge => $"until knowledge {value:N0}",
        RuleType.Nodes => $"until {value} minor nodes available",
        RuleType.Once => skill == "Sell" ? (value <= 0 ? "sell all" : $"sell all but {value:N0}") : "once",
        RuleType.XpGain => $"gain {value:N0} XP",
        RuleType.GoldAtLeast => $"until {value:N0} gold",
        RuleType.Clock => $"until {value / 100 % 24:00}:{value % 100 % 60:00}",
        _ => "until stopped",
    };

    public string Describe(string? productName) =>
        string.Join(" or ", new[] { DescribeRule(Rule, Value, Skill, productName, ItemName) }.Concat(Extra.Select(g => g.Describe(Skill, productName))));
}

/// <summary>Old interrupt rule. Only read from old files: it becomes a step in a "Keep stocked" group (see QueueFile.Migrate).</summary>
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
}

public enum GuardKind { HpBelow, FoodBelow, ItemBelow, BagSlotsBelow, AmmoBelow, PrayerBelow, GoldBelow }

/// <summary>Safety rule: when it trips, the queue pauses (or skips the running step) and stops the running action.</summary>
public sealed class Guard
{
    public bool Enabled { get; set; } = true;
    [JsonConverter(typeof(JsonStringEnumConverter))] public GuardKind Kind { get; set; } = GuardKind.HpBelow;
    public int Value { get; set; } = 30;
    /// <summary>False: pause the whole queue. True: skip only the running step and carry on with the next.</summary>
    public bool SkipStep { get; set; }
    /// <summary>Bank-slot rules only: first sell the items on the junk list; the rule only pauses / skips when that did not free enough slots.</summary>
    public bool SellJunk { get; set; }
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    /// <summary>The trigger in plain words, to follow "Pause the queue if ".</summary>
    public string Describe() => Kind switch
    {
        GuardKind.HpBelow => $"my HP drops below {Value}% (fights only)",
        GuardKind.FoodBelow => $"my selected combat food drops below {Value:N0} (fights only)",
        GuardKind.BagSlotsBelow => $"my bank has fewer than {Value:N0} free slots",
        GuardKind.AmmoBelow => $"my ammo or spell casts left drop below {Value:N0} (fights only)",
        GuardKind.PrayerBelow => $"my prayer points drop below {Value:N0} (fights only)",
        GuardKind.GoldBelow => $"my gold drops below {Value:N0}",
        _ => $"I own fewer than {Value:N0} {ItemName}",
    };
    public string Verb() => (SellJunk ? "Sell junk, else " : "") + (SkipStep ? (SellJunk ? "skip the running step" : "Skip the running step") : (SellJunk ? "pause the queue" : "Pause the queue"));
}

/// <summary>What to do when the queue has finished: start this target and keep it going.</summary>
public sealed class IdleAction
{
    public string Skill { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string TargetName { get; set; } = "";
}

/// <summary>An item on the junk list (sold by "sell junk" bank rules).</summary>
public sealed class JunkItem { public string ItemId { get; set; } = ""; public string ItemName { get; set; } = ""; }

public sealed class QueueFile
{
    public IdleAction? Idle { get; set; }
    public List<JunkItem> Junk { get; set; } = new();
    public List<QueueEntry> Recent { get; set; } = new();
    public List<Guard> Guards { get; set; } = new();
    public bool WasRunning { get; set; }
    public DateTime SavedUtc { get; set; }
    /// <summary>Legacy: read from old files only, then turned into a keep-stocked group and emptied.</summary>
    public List<Interrupt> Interrupts { get; set; } = new();
    public List<QueueEntry> Entries { get; set; } = new();
    /// <summary>Legacy: the old "repeat the whole queue" switch. Ignored; keep-stocked groups replace it.</summary>
    public bool Loop { get; set; }

    /// <summary>Turn old interrupts into one "Keep stocked" group at the end and drop the old switches.</summary>
    public void Migrate()
    {
        var on = Interrupts.Where(i => i.Enabled).ToList();
        if (on.Count > 0)
        {
            string gid = Guid.NewGuid().ToString("N")[..8];
            foreach (var i in on)
                Entries.Add(new QueueEntry
                {
                    GroupId = gid, GroupName = "Keep stocked", GroupKeep = true,
                    Skill = i.Skill, TargetId = i.TargetId, TargetName = i.TargetName,
                    Rule = RuleType.ItemAtLeast, Value = i.RefillTo, ItemId = i.ItemId, ItemName = i.ItemName,
                    When = WhenType.ItemBelow, WhenValue = i.Below,
                });
        }
        Interrupts = new(); Loop = false;
    }
}

internal sealed class QueueModel
{
    private readonly string _path;
    public List<QueueEntry> Entries { get; private set; } = new();
    public List<Guard> Guards { get; private set; } = new();
    public List<JunkItem> Junk { get; private set; } = new();
    /// <summary>The last few different steps added from the form (newest last), offered as one-click buttons.</summary>
    public List<QueueEntry> Recent { get; private set; } = new();
    public IdleAction? Idle { get; set; }
    /// <summary>The runner was running when last saved: carry on once a character is open.</summary>
    public bool WasRunning { get; set; }
    public DateTime SavedUtc { get; private set; }
    public event Action? Changed;
    /// <summary>Raised just before writing so the runner can store its live progress.</summary>
    public event Action? BeforeSave;

    public QueueModel(string dataDir) { _path = Path.Combine(dataDir, "queue.json"); }

    public void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var f = JsonSerializer.Deserialize<QueueFile>(File.ReadAllText(_path)); f?.Migrate(); Entries = f?.Entries ?? new();
            Guards = f?.Guards ?? new(); Junk = f?.Junk ?? new(); Recent = f?.Recent ?? new(); Idle = f?.Idle; WasRunning = f?.WasRunning ?? false; SavedUtc = f?.SavedUtc ?? default;
            // a Running entry is kept only when the runner was running: it is picked up again once a character is open
            if (!WasRunning) foreach (var e in Entries.Where(e => e.State == EntryState.Running)) e.State = EntryState.Pending;
        }
        catch { Entries = new(); }
    }

    public void Save()
    {
        try { BeforeSave?.Invoke(); } catch (Exception ex) { Diag.Swallowed("Model.BeforeSave", ex); }
        SavedUtc = DateTime.UtcNow;
        try { File.WriteAllText(_path, JsonSerializer.Serialize(new QueueFile { Entries = Entries, Guards = Guards, Junk = Junk, Recent = Recent, Idle = Idle, WasRunning = WasRunning, SavedUtc = SavedUtc }, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Diag.Swallowed("Model.Save", ex); }
    }

    /// <summary>The queue as text, for undo.</summary>
    public string SnapshotFile() => JsonSerializer.Serialize(new QueueFile { Entries = Entries });
    public void RestoreFile(string json)
    {
        var f = JsonSerializer.Deserialize<QueueFile>(json); if (f == null) return;
        f.Migrate();
        foreach (var e in f.Entries.Where(e => e.State == EntryState.Running)) e.State = EntryState.Pending;
        Replace(f);
    }
    /// <summary>Swap in another queue. Guards stay as they are.</summary>
    public void Replace(QueueFile f) { f.Migrate(); Entries = f.Entries; Touch(); }
    public void AddGuard(Guard g) { Guards.Add(g); Touch(); }
    public void RemoveGuard(Guard g) { Guards.Remove(g); Touch(); }
    public void Touch() { Save(); Changed?.Invoke(); }
    public void Add(QueueEntry e) { Entries.Add(e); Touch(); }
    public void Remove(QueueEntry e) { Entries.Remove(e); Touch(); }
    public void Move(QueueEntry e, int delta)
    {
        int i = Entries.IndexOf(e), j = i + delta;
        if (i < 0 || j < 0 || j >= Entries.Count) return;
        (Entries[i], Entries[j]) = (Entries[j], Entries[i]); Touch();
    }
    public int RemoveMany(IEnumerable<QueueEntry> es) { var set = es.ToHashSet(); int n = Entries.RemoveAll(set.Contains); if (n > 0) Touch(); return n; }
    /// <summary>Move every selected entry one place up or down, keeping their order; a block stops at the edge.</summary>
    public void MoveMany(IEnumerable<QueueEntry> es, int delta)
    {
        var set = es.ToHashSet(); bool moved = false;
        if (delta < 0) for (int i = 1; i < Entries.Count; i++) { if (set.Contains(Entries[i]) && !set.Contains(Entries[i - 1])) { (Entries[i], Entries[i - 1]) = (Entries[i - 1], Entries[i]); moved = true; } }
        else for (int i = Entries.Count - 2; i >= 0; i--) { if (set.Contains(Entries[i]) && !set.Contains(Entries[i + 1])) { (Entries[i], Entries[i + 1]) = (Entries[i + 1], Entries[i]); moved = true; } }
        if (moved) Touch();
    }
    /// <summary>Copy the entries (fresh state) and put the copies right after the last of them. Returns the copies.</summary>
    /// <summary>Copies of grouped steps get new group ids, so they do not melt into the group they came from.</summary>
    public static void RemapGroups(IEnumerable<QueueEntry> es)
    {
        var map = new Dictionary<string, string>();
        foreach (var e in es) if (e.GroupId != "") { if (!map.TryGetValue(e.GroupId, out var g)) map[e.GroupId] = g = Guid.NewGuid().ToString("N")[..8]; e.GroupId = g; e.GroupRound = 0; }
    }
    /// <summary>A fresh copy of a step (waiting, no run data, no group).</summary>
    public static QueueEntry Clone(QueueEntry e)
    {
        var c = JsonSerializer.Deserialize<QueueEntry>(JsonSerializer.Serialize(e))!;
        c.State = EntryState.Pending; c.Note = ""; c.RunBase = 0; c.RunKills = 0; c.RunElapsedMs = 0; c.RunXpBase = 0; c.Resume = false;
        c.GroupId = ""; c.GroupName = ""; c.GroupKeep = false; c.GroupOff = false; c.GroupRepeat = 0; c.GroupRound = 0;
        return c;
    }

    /// <summary>Remember a step for the "Recent" buttons (max 6, same step only once).</summary>
    public void Remember(QueueEntry e)
    {
        var c = Clone(e);
        Recent.RemoveAll(r => r.Skill == c.Skill && r.TargetId == c.TargetId && r.Rule == c.Rule && r.Value == c.Value && r.When == c.When && r.WhenValue == c.WhenValue && r.ItemId == c.ItemId);
        Recent.Add(c); if (Recent.Count > 6) Recent.RemoveAt(0);
    }

    public List<QueueEntry> Duplicate(IEnumerable<QueueEntry> es)
    {
        var src = Entries.Where(es.ToHashSet().Contains).ToList(); if (src.Count == 0) return new();
        var copies = src.Select(e => { var c = JsonSerializer.Deserialize<QueueEntry>(JsonSerializer.Serialize(e))!; c.State = EntryState.Pending; c.Note = ""; c.RunBase = 0; c.RunKills = 0; c.RunElapsedMs = 0; c.RunXpBase = 0; return c; }).ToList();
        RemapGroups(copies);
        Entries.InsertRange(Entries.IndexOf(src[^1]) + 1, copies); Touch(); return copies;
    }
    /// <summary>Insert pasted steps right after the given entry (or at the end). Returns the inserted ones.</summary>
    public void InsertAfter(QueueEntry? anchor, List<QueueEntry> es)
    {
        int at = anchor == null ? Entries.Count : Entries.IndexOf(anchor) + 1; if (at <= 0 && anchor != null) at = Entries.Count;
        Entries.InsertRange(at, es); Touch();
    }
    /// <summary>Drag and drop: move the entries (kept in their order) so they sit where the target is. Dragging down puts them after it, up puts them before it.</summary>
    public void MoveTo(IEnumerable<QueueEntry> es, QueueEntry target)
    {
        var set = es.ToHashSet(); if (set.Count == 0 || set.Contains(target)) return;
        var moving = Entries.Where(set.Contains).ToList();
        bool down = Entries.IndexOf(moving[0]) < Entries.IndexOf(target);
        Entries.RemoveAll(set.Contains);
        int at = Entries.IndexOf(target) + (down ? 1 : 0);
        Entries.InsertRange(at, moving); Touch();
    }
    /// <summary>Move the entries (kept in order) so they sit at index `at` of the list that is left once they are taken out.</summary>
    public void MoveToIndex(IEnumerable<QueueEntry> es, int at, string? joinGroup = null)
    {
        var set = es.ToHashSet(); var moving = Entries.Where(set.Contains).ToList(); if (moving.Count == 0) return;
        var before = Entries.ToList();
        Entries.RemoveAll(set.Contains);
        int pos = Math.Clamp(at, 0, Entries.Count);
        Entries.InsertRange(pos, moving);
        var groupsBefore = before.ToDictionary(e => e, e => e.GroupId);
        FixGroupsAfterMove(set, pos, moving.Count, joinGroup);
        if (!Entries.SequenceEqual(before) || Entries.Any(e => e.GroupId != groupsBefore[e])) Touch();
    }

    /// <summary>After a drop: a step dropped between two members of a group joins it; one left alone outside its group leaves it; a group cut in two gets a fresh id for the second part.</summary>
    private void FixGroupsAfterMove(HashSet<QueueEntry> set, int pos, int n, string? joinGroup)
    {
        // where the user meant it to land: onto a member of a group = in that group; onto a plain card or a group header = outside.
        // Without that hint (a plain move) it joins a group only when dropped between two of its steps.
        string above = pos > 0 ? Entries[pos - 1].GroupId : "", below = pos + n < Entries.Count ? Entries[pos + n].GroupId : "";
        string target = joinGroup ?? (above != "" && above == below ? above : "");
        var anchor = target == "" ? null : Entries.FirstOrDefault(x => x.GroupId == target && !set.Contains(x));
        if (anchor == null) target = "";
        string tName = anchor?.GroupName ?? ""; bool tKeep = anchor?.GroupKeep ?? false, tOff = anchor?.GroupOff ?? false; int tRep = anchor?.GroupRepeat ?? 0, tRound = anchor?.GroupRound ?? 0;
        foreach (var e in set)
        {
            bool whole = e.GroupId != "" && Entries.Where(x => x.GroupId == e.GroupId).All(set.Contains);
            if (whole) continue;   // a whole group being moved keeps its identity
            e.GroupId = target; e.GroupName = tName; e.GroupKeep = tKeep; e.GroupOff = tOff; e.GroupRepeat = tRep; e.GroupRound = tRound;
        }
        // a group that is no longer one unbroken run: later runs become groups of their own
        var seen = new HashSet<string>(); string prev = "";
        for (int i = 0; i < Entries.Count; i++)
        {
            string g = Entries[i].GroupId;
            if (g != "" && g != prev && !seen.Add(g))
            {
                string fresh = Guid.NewGuid().ToString("N")[..8];
                for (int j = i; j < Entries.Count && Entries[j].GroupId == g; j++) Entries[j].GroupId = fresh;
                seen.Add(fresh); g = fresh;
            }
            prev = g;
        }
    }

    /// <summary>Put the entries together into one group at the place of the first of them. If any already belong to a group, that group is extended (all of its steps come along).</summary>
    public string Group(IEnumerable<QueueEntry> es)
    {
        var set = es.ToHashSet(); var sel = Entries.Where(set.Contains).ToList(); if (sel.Count == 0) return "";
        string gid = sel.Select(e => e.GroupId).FirstOrDefault(g => g != "") ?? Guid.NewGuid().ToString("N")[..8];
        string name = sel.FirstOrDefault(e => e.GroupId == gid && e.GroupName != "")?.GroupName ?? "Group";
        var all = Entries.Where(e => set.Contains(e) || e.GroupId == gid).ToList();
        int at = Entries.IndexOf(all[0]);
        Entries.RemoveAll(all.Contains); Entries.InsertRange(Math.Min(at, Entries.Count), all);
        var like = all.FirstOrDefault(e => e.GroupId == gid);
        bool keep = like?.GroupKeep ?? false, off = like?.GroupOff ?? false; int rep = like?.GroupRepeat ?? 0, round = like?.GroupRound ?? 0;
        foreach (var e in all) { e.GroupId = gid; e.GroupName = name; e.GroupKeep = keep; e.GroupOff = off; e.GroupRepeat = rep; e.GroupRound = round; }
        Touch(); return gid;
    }

    /// <summary>Take the entries out of their group; the steps stay where they are.</summary>
    public void Ungroup(IEnumerable<QueueEntry> es) { foreach (var e in es) { e.GroupId = ""; e.GroupName = ""; e.GroupKeep = false; e.GroupOff = false; e.GroupRepeat = 0; e.GroupRound = 0; } Touch(); }

    /// <summary>Switch a group between "run in order" and "keep stocked".</summary>
    public void SetGroupKeep(string gid, bool keep) { foreach (var e in Entries.Where(e => e.GroupId == gid)) { e.GroupKeep = keep; if (!keep) e.Note = ""; if (e.State is EntryState.Done or EntryState.Skipped or EntryState.Failed) e.State = EntryState.Pending; } Touch(); }
    /// <summary>Switch a group on or off.</summary>
    public void SetGroupOff(string gid, bool off) { foreach (var e in Entries.Where(e => e.GroupId == gid)) e.GroupOff = off; Touch(); }
    public void RenameGroup(string gid, string name) { foreach (var e in Entries.Where(e => e.GroupId == gid)) e.GroupName = name; Touch(); }
    public void ClearFinished() { Entries.RemoveAll(e => e.State is EntryState.Done or EntryState.Failed or EntryState.Skipped); Touch(); }
    public void ResetAll() { foreach (var e in Entries) { e.State = EntryState.Pending; e.Note = ""; e.GroupRound = 0; } Touch(); }
    /// <summary>How often a group runs: 1 = once, N times, -1 = until stopped. Starts counting again.</summary>
    public void SetGroupRepeat(string gid, int times) { foreach (var e in Entries.Where(e => e.GroupId == gid)) { e.GroupRepeat = times; e.GroupRound = 0; } Touch(); }
}
