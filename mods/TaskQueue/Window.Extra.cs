using Godot;
using GamesByMalcs.Melvor2;

namespace TaskQueue;

/// <summary>The extras around the step list: search, recently added steps, the junk list, repeating groups, finish times,
/// the history section and the built-in example queues.</summary>
internal sealed partial class QueueWindow
{
    public History? History { get; set; }
    private const int SecHistory = 4;
    private LineEdit _filter = null!;
    private HFlowContainer _recentBox = null!;
    private VBoxContainer _recentWrap = null!;
    private VBoxContainer _histRows = null!, _junkRows = null!;
    private Label _histToday = null!;
    private LineEdit _jItemSearch = null!; private OptionButton _jItemPick = null!; private List<(string Id, string Name)> _jItemMatches = new();
    private CheckBox _guardJunk = null!;
    private bool _histDirty = true;

    // ---- search
    private Control BuildFilter()
    {
        _filter = new LineEdit { PlaceholderText = "🔍 find a step…", ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0), TooltipText = "Only show steps whose skill, name or goal contains this text" };
        _filter.TextChanged += _ => ApplyFilter();
        return _filter;
    }

    /// <summary>Hide the steps that do not match the search box (and group headers without a match). Folding still applies.</summary>
    private void ApplyFilter()
    {
        var q = _filter?.Text.Trim() ?? "";
        foreach (var (card, e) in _cardOf.Select(kv => (kv.Value, kv.Key)))
        {
            bool folded = e.GroupId != "" && _collapsed.Contains(e.GroupId);
            card.Visible = (q == "" ? !folded : Matches(e, q));
        }
        foreach (var (head, members) in _heads) head.Visible = q == "" || members.Any(m => Matches(m, q)) || (members[0].GroupName.Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    private bool Matches(QueueEntry e, string q) => _rowText.TryGetValue(e, out var t) ? t.Contains(q, StringComparison.OrdinalIgnoreCase) || e.GroupName.Contains(q, StringComparison.OrdinalIgnoreCase) : true;

    // ---- finish times
    /// <summary>When each still-open step should be done, counting the steps before it (only while every earlier step has an estimate).</summary>
    private Dictionary<QueueEntry, DateTime> FinishTimes()
    {
        var map = new Dictionary<QueueEntry, DateTime>(); double acc = 0;
        foreach (var e in _model.Entries)
        {
            if (!e.IsOrdered() || e.State is not (EntryState.Pending or EntryState.Running)) continue;
            if (_runner.Estimate(e, TargetOf(e)) is not double ms) break;
            acc += ms; map[e] = DateTime.Now.AddMilliseconds(acc);
        }
        return map;
    }

    /// <summary>"23:40" within the next 24 hours, else "Thu 06:53".</summary>
    private static string Clock(DateTime t) => t - DateTime.Now < TimeSpan.FromHours(24) ? t.ToString("HH:mm") : t.ToString("ddd HH:mm");

    private string QueueDoneAt()
    {
        var open = _model.Entries.Where(e => e.IsOrdered() && e.State is EntryState.Pending or EntryState.Running).ToList();
        if (open.Count == 0) return "";
        var f = FinishTimes(); return f.TryGetValue(open[^1], out var t) ? Clock(t) : "";
    }

    // ---- recently added steps (one click adds the same step again)
    private Control BuildRecent()
    {
        _recentWrap = new VBoxContainer(); _recentWrap.AddThemeConstantOverride("separation", 4);
        var cap = new Label { Text = "Recent — click to add again" }; cap.AddThemeColorOverride("font_color", Muted); cap.AddThemeFontSizeOverride("font_size", 12);
        _recentBox = new HFlowContainer(); _recentBox.AddThemeConstantOverride("h_separation", 4); _recentBox.AddThemeConstantOverride("v_separation", 4);
        _recentWrap.AddChild(cap); _recentWrap.AddChild(_recentBox);
        FillRecent();
        return _recentWrap;
    }

    private void FillRecent()
    {
        if (_recentBox == null) return;
        foreach (var c in _recentBox.GetChildren()) { _recentBox.RemoveChild(c); c.QueueFree(); }
        foreach (var r in _model.Recent.AsEnumerable().Reverse())
        {
            var rr = r; var tgt = TargetOf(rr);
            var b = _ctx.GameStyle.Button(new Button { Text = $"{rr.TargetName} · {rr.Describe(tgt?.Product?.DisplayName.ToString())}", ClipText = true, CustomMinimumSize = new Vector2(0, 28),
                TooltipText = $"Add again: {rr.Skill}: {rr.TargetName}, {rr.Describe(tgt?.Product?.DisplayName.ToString())}" + (rr.When != WhenType.Always ? ", only if " + rr.DescribeWhen(tgt?.Product?.DisplayName.ToString()) : "") });
            b.AddThemeFontSizeOverride("font_size", 12);
            b.Pressed += () => { var snap = _model.SnapshotFile(); var c = QueueModel.Clone(rr); _model.InsertAfter(null, new List<QueueEntry> { c }); ShowToast($"Added {c.TargetName} again.", snap); };
            _recentBox.AddChild(b);
        }
        _recentWrap.Visible = _model.Recent.Count > 0;
    }

    // ---- repeating groups
    private static readonly int[] RepeatSteps = { 1, 2, 3, 5, 10, -1 };
    private Button RepeatButton(List<QueueEntry> m)
    {
        int rep = m[0].GroupRepeat is 0 ? 1 : m[0].GroupRepeat, round = m[0].GroupRound;
        var b = _ctx.GameStyle.Button(new Button { Text = rep == -1 ? "↻ ∞" : rep == 1 ? "↻ 1×" : $"↻ {Math.Min(round + 1, rep)}/{rep}", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = "How often this plan runs. Click to change: once, 2, 3, 5, 10 times, or until you stop it (∞).\nWhen every step of a round is done, the steps start again." + (rep != 1 ? $"\nNow in round {round + 1}." : "") });
        if (rep != 1) b.Modulate = new Color(0.75f, 0.9f, 1f);
        b.Pressed += () => { int i = Array.IndexOf(RepeatSteps, rep); _model.SetGroupRepeat(m[0].GroupId, RepeatSteps[(i + 1) % RepeatSteps.Length]); };
        return b;
    }

    // ---- junk list (sold by bank-slot safety rules that have "sell junk first")
    private Control BuildJunk()
    {
        var gs = _ctx.GameStyle;
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 4);
        var cap = new Label { Text = "Junk list", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) };
        var bold = GameFont("Bold"); if (bold != null) cap.AddThemeFontOverride("font", bold);
        box.AddChild(cap);
        var hint = new Label { Text = "A \"free bank slots\" rule with \"sell junk first\" sells all of these before it stops anything.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) };
        hint.AddThemeColorOverride("font_color", Muted); hint.AddThemeFontSizeOverride("font_size", 12); box.AddChild(hint);
        _junkRows = new VBoxContainer(); _junkRows.AddThemeConstantOverride("separation", 2); box.AddChild(_junkRows);
        _jItemSearch = new LineEdit { PlaceholderText = "search item…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        _jItemPick = gs.Button(new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0), ClipText = true, FitToLongestItem = false });
        _jItemSearch.TextChanged += t =>
        {
            _jItemPick.Clear(); _jItemMatches.Clear();
            if (_ctx.CurrentGame is Game gg && t.Trim().Length >= 2) { _jItemMatches = Skills.AllItems(gg).Where(i => i.Name.Contains(t.Trim(), StringComparison.OrdinalIgnoreCase)).Take(40).ToList(); foreach (var mm in _jItemMatches) _jItemPick.AddItem(mm.Name); }
        };
        var add = gs.Button(new Button { Text = "+ Junk", TooltipText = "Put the picked item on the junk list" });
        add.Pressed += () =>
        {
            int i = _jItemPick.Selected; if (i < 0 || i >= _jItemMatches.Count) { _msg.Text = "Search for an item first."; return; }
            var (id, name) = _jItemMatches[i]; if (_model.Junk.Any(j => j.ItemId == id)) return;
            _model.Junk.Add(new JunkItem { ItemId = id, ItemName = name }); _model.Touch(); _jItemSearch.Text = ""; _jItemPick.Clear();
        };
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 6); row.AddChild(_jItemSearch); row.AddChild(_jItemPick); row.AddChild(add);
        box.AddChild(row);
        return box;
    }

    private void FillJunk()
    {
        if (_junkRows == null) return;
        foreach (var c in _junkRows.GetChildren()) { _junkRows.RemoveChild(c); c.QueueFree(); }
        if (_model.Junk.Count == 0) { var l = new Label { Text = "Empty." }; l.AddThemeColorOverride("font_color", Muted); l.AddThemeFontSizeOverride("font_size", 12); _junkRows.AddChild(l); return; }
        foreach (var j in _model.Junk.ToList())
        {
            var jj = j; var r = new HBoxContainer(); r.AddThemeConstantOverride("separation", 6);
            var l = new Label { Text = jj.ItemName, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(60, 0) }; l.AddThemeFontSizeOverride("font_size", 13);
            var x = _ctx.GameStyle.Button(new Button { Text = "✕", TooltipText = "Take it off the junk list" }); x.AddThemeFontSizeOverride("font_size", 11);
            x.Pressed += () => { _model.Junk.Remove(jj); _model.Touch(); };
            r.AddChild(l); r.AddChild(x); _junkRows.AddChild(r);
        }
    }

    // ---- history section
    private Control BuildHistory()
    {
        var gs = _ctx.GameStyle;
        var body = new VBoxContainer(); body.AddThemeConstantOverride("separation", 6);
        _histToday = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) };
        var clear = gs.Button(new Button { Text = "Clear", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Forget the whole history" });
        clear.Pressed += () => History?.Clear();
        var top = new HBoxContainer(); top.AddThemeConstantOverride("separation", 8); _histToday.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; top.AddChild(_histToday); top.AddChild(clear);
        body.AddChild(Card(top));
        _histRows = new VBoxContainer(); _histRows.AddThemeConstantOverride("separation", 3); body.AddChild(_histRows);
        if (History != null) History.Changed += () => _histDirty = true;
        return body;
    }

    private void FillHistory()
    {
        if (_histRows == null || History == null || !_histDirty) return;
        _histDirty = false;
        foreach (var c in _histRows.GetChildren()) { _histRows.RemoveChild(c); c.QueueFree(); }
        var (runs, ms, xp) = History.Today();
        _histToday.Text = runs == 0 ? "Nothing run today yet." : $"Today: {runs} run{(runs == 1 ? "" : "s")}, {Pace.Format(ms)}" + (xp > 0 ? $", {xp:N0} XP" : "");
        if (History.Items.Count == 0) { var l = new Label { Text = "Every step the queue runs is listed here: how long it took and what it brought in.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; l.AddThemeColorOverride("font_color", Muted); _histRows.AddChild(l); return; }
        foreach (var h in History.Items.AsEnumerable().Reverse().Take(60))
        {
            var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 0);
            var l1 = new HBoxContainer(); l1.AddThemeConstantOverride("separation", 6);
            var when = new Label { Text = h.At.Date == DateTime.Now.Date ? h.At.ToString("HH:mm") : h.At.ToString("dd MMM HH:mm") }; when.AddThemeColorOverride("font_color", Muted); when.AddThemeFontSizeOverride("font_size", 12);
            var name = new Label { Text = $"{h.Skill}: {h.Target}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(60, 0), TooltipText = h.Note }; name.AddThemeFontSizeOverride("font_size", 13);
            name.MouseFilter = Control.MouseFilterEnum.Stop;
            var oc = new Label { Text = h.Outcome }; oc.AddThemeFontSizeOverride("font_size", 12);
            oc.AddThemeColorOverride("font_color", h.Outcome == "Done" ? Green : h.Outcome == "Failed" ? Salmon : Muted);
            l1.AddChild(when); l1.AddChild(name); l1.AddChild(oc);
            var parts = new List<string> { Pace.Format(h.Ms) };
            if (h.Xp > 0) parts.Add($"{h.Xp:N0} XP"); if (h.Items > 0) parts.Add($"{h.Items:N0} {h.Product}");
            var ph = h.PerHour(); if (ph != "") parts.Add(ph);
            var l2 = new Label { Text = string.Join("  ·  ", parts), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; l2.AddThemeColorOverride("font_color", Muted); l2.AddThemeFontSizeOverride("font_size", 12);
            box.AddChild(l1); box.AddChild(l2);
            _histRows.AddChild(box);
        }
    }

    // ---- example queues
    public static readonly string[] Examples = { "Gather round (repeats)", "Every gathering skill +1 level", "Overnight: mine until 07:00", "Sell junk and carry on (safety rule)" };

    /// <summary>Add a ready-made plan, built from what this character has unlocked. Returns what was added (for the message).</summary>
    public string AddExample(int i)
    {
        if (_ctx.CurrentGame is not Game g) return "Open a character first.";
        if (_targets.Count == 0) { if (_skill == null) _targets = Skills.All(g); else LoadTargets(); }   // window not built yet (dev command): no pickers to fill
        var snap = _model.SnapshotFile();
        QueueEntry Best(string skill, RuleType rule, int value) => new() { Skill = skill, TargetId = Skills.BestId, TargetName = "★ Best XP/h", Rule = rule, Value = value };
        var skills = Skills.BestSkills.Where(s => _targets.Any(t => t.Skill == s && t.Id == Skills.BestId)).ToList();
        List<QueueEntry> steps; string name;
        switch (i)
        {
            case 0:
                steps = skills.Take(3).Select(s => Best(s, RuleType.Minutes, 20)).ToList(); name = "Gather round"; break;
            case 1:
                steps = skills.Select(s => { var lv = _targets.First(t => t.Skill == s).Level(); return Best(s, RuleType.LevelReach, Math.Min(lv + 1, 99)); }).ToList(); name = "+1 level each"; break;
            case 2:
                steps = skills.Contains("Mining") ? new() { Best("Mining", RuleType.Clock, 700) } : new(); name = "Overnight"; break;
            default:
                if (!_model.Guards.Any(x => x.Kind == GuardKind.BagSlotsBelow && x.SellJunk))
                    _model.AddGuard(new Guard { Kind = GuardKind.BagSlotsBelow, Value = 3, SellJunk = true, SkipStep = false });
                OpenSection(SecSafety);
                ShowToast("Added the rule \"sell junk, else pause, if fewer than 3 free bank slots\". Put items on the junk list below it.", snap);
                return "";
        }
        if (steps.Count == 0) return "Nothing unlocked for this example yet.";
        var gid = Guid.NewGuid().ToString("N")[..8];
        if (steps.Count > 1) foreach (var s in steps) { s.GroupId = gid; s.GroupName = name; s.GroupRepeat = i == 0 ? -1 : 0; }
        _model.InsertAfter(null, steps);
        ShowToast($"Added the example \"{Examples[i]}\" ({steps.Count} step{(steps.Count == 1 ? "" : "s")}).", snap);
        return "";
    }
}
