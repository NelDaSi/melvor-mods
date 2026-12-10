using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: header, side-pane sections, compact switch, toast and undo, shared styling helpers.</summary>
internal sealed partial class QueueWindow
{
    /// <summary>Old tab numbers (dev driver, older callers): 0 = steps / add form, 1 = rules, 2 = saved queues.</summary>
    public void ShowTab(int i) => OpenSection(i switch { 1 => SecSafety, 2 => SecSaved, 3 => SecIdle, 4 => SecHistory, _ => SecAdd });

    /// <summary>Open one section of the side pane and fold the others.</summary>
    public void OpenSection(int i)
    {
        if (_secs.Count == 0) return;
        _openSec = Math.Clamp(i, 0, _secs.Count - 1);
        for (int k = 0; k < _secs.Count; k++)
        {
            var (head, _, body, title) = _secs[k]; bool open = k == _openSec;
            body.Visible = open;
            body.GetParent<Control>().SizeFlagsVertical = open ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkBegin;
            if (open) { _paneScroll = (ScrollContainer)body; _paneScroll.ScrollVertical = 0; }
            head.Text = (open ? "▾  " : "▸  ") + (k == SecAdd && _selected.Count == 1 ? "Edit step" : title);
            head.Modulate = open ? Colors.White : new Color(0.82f, 0.82f, 0.82f);
        }
        if (_formReady) SaveSize();   // remember which section was open
        RefreshSummaries();
    }

    /// <summary>The short text on the right of each section header, so the folded ones still say what they hold.</summary>
    private void RefreshSummaries()
    {
        if (_secs.Count < 5) return;
        var today = History?.Today(); _secs[SecHistory].Sum.Text = today is { Runs: > 0 } tt ? $"today {tt.Runs} runs, {Pace.Format(tt.Ms)}" : "";
        int on = _model.Guards.Count(g => g.Enabled), all = _model.Guards.Count;
        _secs[SecAdd].Sum.Text = _addGroup != null ? "into a group" : _selected.Count > 1 ? $"{_selected.Count} selected" : "";
        _secs[SecSafety].Sum.Text = all == 0 ? "none yet" : on == all ? $"{all} on" : $"{on} of {all} on";
        _secs[SecSafety].Sum.Modulate = all == 0 ? new Color(1f, 0.75f, 0.6f) : Colors.White;
        _secs[SecIdle].Sum.Text = _model.Idle == null ? "stand still" : _model.Idle.TargetName;
        int saved = Saved.Names.Count();
        _secs[SecSaved].Sum.Text = saved == 0 ? "none" : $"{saved} saved";
        RefreshSafetyChip();
        var head0 = _secs[SecAdd].Head; head0.Text = (_openSec == SecAdd ? "▾  " : "▸  ") + (_selected.Count == 1 ? "Edit step" : "Add a step");
    }

    /// <summary>Switch the compact view (one line per step) on or off and remember it.</summary>
    public void SetCompact(bool on)
    {
        _compact = on; SaveSize();
        if (_compactBtn != null) { _compactBtn.SetPressedNoSignal(on); _compactBtn.Modulate = on ? new Color(0.7f, 1f, 0.7f) : Colors.White; }
        ApplyCompactChrome(); _dirty = true;
    }

    /// <summary>The parts outside the list that change with the compact view: a slimmer header strip.</summary>
    private void ApplyCompactChrome()
    {
        if (_startPause == null) return;
        _startPause.CustomMinimumSize = new Vector2(_compact ? 96 : 116, _compact ? 40 : 56);
        _totalLine.Visible = !_compact;
        if (_compactBtn != null) _compactBtn.Modulate = _compact ? new Color(0.7f, 1f, 0.7f) : Colors.White;
        _rows.AddThemeConstantOverride("separation", _compact ? 3 : 5);
    }

    private static readonly Color Muted = new(0.70f, 0.67f, 0.60f);

    private static readonly Color Gold = new(0.85f, 0.64f, 0.25f);

    private static readonly Color Green = new(0.56f, 0.82f, 0.54f);

    private static readonly Color Salmon = new(0.93f, 0.60f, 0.50f);

    private static StyleBoxFlat Round(Color bg, Color? border = null, int r = 4, int m = 0)
    {
        var sb = new StyleBoxFlat { BgColor = bg, CornerRadiusTopLeft = r, CornerRadiusTopRight = r, CornerRadiusBottomLeft = r, CornerRadiusBottomRight = r, ContentMarginLeft = m, ContentMarginRight = m, ContentMarginTop = m, ContentMarginBottom = m };
        if (border is Color c) { sb.BorderColor = c; sb.SetBorderWidthAll(1); }
        return sb;
    }

    private static StyleBoxFlat StripStyle() { var sb = Round(new Color(0.05f, 0.05f, 0.05f, 0.85f), new Color(0.30f, 0.27f, 0.20f), 6); sb.ContentMarginLeft = 12; sb.ContentMarginRight = 12; sb.ContentMarginTop = 10; sb.ContentMarginBottom = 10; return sb; }

    /// <summary>A thin progress bar in the game's gold.</summary>
    private static ProgressBar Bar(float height)
    {
        var b = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(0, height), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        b.AddThemeStyleboxOverride("background", Round(new Color(0.23f, 0.20f, 0.16f), null, (int)(height / 2)));
        b.AddThemeStyleboxOverride("fill", Round(Gold, null, (int)(height / 2)));
        return b;
    }

    private static void BarColor(ProgressBar b, Color c) => b.AddThemeStyleboxOverride("fill", Round(c, null, (int)(b.CustomMinimumSize.Y / 2)));

    private void UpdateHeader()
    {
        bool running = _runner.State == RunnerState.Running;
        _startPause.Text = running ? "Pause" : "Start";
        _startPause.Modulate = running ? new Color(1f, 0.85f, 0.5f) : new Color(0.7f, 1f, 0.7f);
        var cur = _runner.Current;
        var t = cur == null ? null : _targets.FirstOrDefault(x => x.Skill == cur.Skill && x.Id == cur.TargetId);
        if (running && cur != null)
        {
            var product = t?.Product?.DisplayName.ToString();
            _nowName.Text = $"{cur.Skill}: {cur.TargetName}";
            var est = _runner.Estimate(cur, t);
            _nowDetail.Text = _runner.Progress + (est is double ms && ms > 0 ? $"  ·  {Pace.Format(ms)} left" : "");
            _nowBar.Value = _runner.Fraction; BarColor(_nowBar, Gold);
        }
        else
        {
            _nowName.Text = running ? (_runner.Idling ? "Watching your stock" : "Starting…") : _runner.State == RunnerState.Paused ? "Paused" : "Nothing running";
            _nowDetail.Text = ""; _nowBar.Value = 0;
        }
        _totalLine.Text = running ? TotalLeftLine() : _runner.Status is { Length: > 0 } and not "Idle" ? _runner.Status : $"{_model.Entries.Count} step{(_model.Entries.Count == 1 ? "" : "s")} in the queue. Press Start to run them.";
    }

    private string TotalLeftLine()
    {
        int open = _model.Entries.Count(e => e.IsOrdered() && e.State is EntryState.Pending or EntryState.Running);
        var left = TotalLeft().Trim().TrimStart('(').TrimEnd(')');
        var at = QueueDoneAt();
        return open == 0 ? _runner.Status : $"{(left == "" ? "" : "Whole queue done in " + left.Replace(" left", "") + (at != "" ? $" (at {at})" : "") + "  ·  ")}{open} step{(open == 1 ? "" : "s")} left";
    }

    // ---- toast with undo
    private void ShowToast(string text, string? snapshot)
    {
        if (_msg == null || _toast == null) { _ctx.Log.Info("task queue: " + text); return; }   // window not built yet (dev commands): log it instead
        _msg.Text = text; _undoSnap = snapshot; _undoText = text; UpdateToast();
    }

    private void UndoLast()
    {
        if (_undoSnap == null) return;
        var snap = _undoSnap; _undoSnap = null;
        if (_runner.State == RunnerState.Running) _runner.Pause();
        _model.RestoreFile(snap); _selected.Clear(); _anchor = null;
        _msg.Text = "Undone."; _lastToast = ""; UpdateToast();
    }

    /// <summary>Show the toast while there is a message; drop it (and its Undo) a few seconds after the last change.</summary>
    private void UpdateToast()
    {
        var text = _msg.Text;
        if (text != _lastToast) { _lastToast = text; _toastAt = Godot.Time.GetTicksMsec(); }
        if (text != "" && Godot.Time.GetTicksMsec() - _toastAt > _ctx.Settings.GetNumber("toast") * 1000) { _msg.Text = ""; _undoSnap = null; text = ""; _lastToast = ""; }
        _toast.Visible = text != "";
        _undoBtn.Visible = _undoSnap != null && text == _undoText;
    }

    /// <summary>A heading inside a tab, in the cream of the game's ribbons.</summary>
    private static Label Section(string text)
    {
        var l = new Label { Text = text };
        var bold = GameFont("Bold"); if (bold != null) l.AddThemeFontOverride("font", bold);
        l.AddThemeFontSizeOverride("font_size", 16);
        l.AddThemeColorOverride("font_color", Colors.White);
        return l;
    }

    /// <summary>A dark inset row, like the game's stat rows.</summary>
    private static PanelContainer Card(Control content, bool selected = false)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var sb = new StyleBoxFlat { BgColor = selected ? new Color(0.16f, 0.14f, 0.07f, 0.95f) : new Color(0.05f, 0.05f, 0.05f, 0.85f), BorderColor = selected ? new Color(0.93f, 0.84f, 0.6f) : new Color(0.22f, 0.22f, 0.22f), CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 5, ContentMarginBottom = 5 };
        sb.SetBorderWidthAll(1);
        card.AddThemeStyleboxOverride("panel", sb); card.AddChild(content); return card;
    }

    /// <summary>"about 1h 20m left" for the whole queue; "+ more" when some steps cannot be estimated yet.</summary>
    private string TotalLeft()
    {
        if (_runner.State != RunnerState.Running) return "";
        double total = 0; bool unknown = false; int open = 0;
        foreach (var e in _model.Entries)
        {
            if (!e.IsOrdered() || e.State is not (EntryState.Pending or EntryState.Running)) continue;
            open++; var ms = _runner.Estimate(e, _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId));
            if (ms is double m) total += m; else unknown = true;
        }
        if (open == 0 || (total <= 0 && unknown)) return "";
        return $"   (about {Pace.Format(total)} left{(unknown ? " + more" : "")})";
    }

    private void FillIdleTargets()
    {
        if (_idleSkill == null) return;
        var keep = _idleShown.Count > 0 && _idleTarget.Selected >= 0 && _idleTarget.Selected < _idleShown.Count ? _idleShown[_idleTarget.Selected].Id : null;
        _idleTarget.Clear();
        string sk = _idleSkill.Selected >= 0 ? _idleSkill.GetItemText(_idleSkill.Selected) : "";
        _idleShown = _targets.Where(t => t.Unlocked && t.Skill == sk && t.Instant == null && t.Id != Skills.BestId).ToList();
        foreach (var t in _idleShown) _idleTarget.AddItem(t.Name);
        int again = keep == null ? -1 : _idleShown.FindIndex(t => t.Id == keep); if (again >= 0) _idleTarget.Select(again);
    }

    private void SetIdle()
    {
        if (_idleTarget.Selected < 0 || _idleTarget.Selected >= _idleShown.Count) { _msg.Text = "Pick a skill and a target for your character to do."; return; }
        var t = _idleShown[_idleTarget.Selected];
        _msg.Text = ""; _model.Idle = new IdleAction { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name }; _model.Touch();
    }

    private static (Color Bg, Color Fg) SkillColors(string skill) => skill switch
    {
        "Mining" => (new Color(0.23f, 0.29f, 0.37f), new Color(0.81f, 0.88f, 0.97f)),
        "Smithing" => (new Color(0.37f, 0.25f, 0.15f), new Color(0.96f, 0.83f, 0.66f)),
        "Woodcutting" => (new Color(0.18f, 0.29f, 0.18f), new Color(0.79f, 0.94f, 0.77f)),
        "Fishing" => (new Color(0.15f, 0.29f, 0.31f), new Color(0.74f, 0.93f, 0.95f)),
        "Cooking" => (new Color(0.35f, 0.18f, 0.16f), new Color(0.97f, 0.79f, 0.76f)),
        "Combat" => (new Color(0.40f, 0.15f, 0.15f), new Color(0.98f, 0.75f, 0.75f)),
        "Astrology" => (new Color(0.25f, 0.20f, 0.40f), new Color(0.84f, 0.79f, 0.98f)),
        _ => (new Color(0.27f, 0.25f, 0.21f), new Color(0.90f, 0.86f, 0.78f)),
    };

    private static Control Badge(string skill)
    {
        var (bg, fg) = SkillColors(skill);
        var p = new PanelContainer { CustomMinimumSize = new Vector2(40, 40), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", Round(bg, null, 8));
        var l = new Label { Text = skill.Length >= 2 ? skill[..2] : skill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        var bold = GameFont("Bold"); if (bold != null) l.AddThemeFontOverride("font", bold);
        l.AddThemeFontSizeOverride("font_size", 14); l.AddThemeColorOverride("font_color", fg);
        p.AddChild(l); return p;
    }

    /// <summary>Compact view: one step on one short line (badge, name, goal, a thin bar, time left, state, Run/Retry, ✕).
    /// Conditions, loadout, extra goals and notes move into the tooltip; a failed step shows its note in the line.</summary>
    private PanelContainer StepRow(QueueEntry entry, int n, string? product, string when, string left, SkillTarget? tgt, bool child = false)
    {
        var gs = _ctx.GameStyle;
        var (word, col) = entry.State switch
        {
            EntryState.Running => ("Running", Gold), EntryState.Done => ("Done", Green), EntryState.Failed => ("Failed", Salmon),
            EntryState.Skipped => ("Skipped", Muted), _ => ("Waiting", Muted),
        };
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
        if (child) row.AddChild(new Control { CustomMinimumSize = new Vector2(14, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        row.AddChild(Grip());
        var badge = Badge(entry.Skill); badge.CustomMinimumSize = new Vector2(26, 26); badge.GetChild<Label>(0).AddThemeFontSizeOverride("font_size", 11); row.AddChild(badge);
        var bold = GameFont("Bold");
        var name = new Label { Text = $"{n}. {entry.TargetName}", MouseFilter = Control.MouseFilterEnum.Ignore, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(130, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        if (bold != null) name.AddThemeFontOverride("font", bold); name.AddThemeFontSizeOverride("font_size", 14);
        row.AddChild(name);
        var goal = new Label { Text = entry.Describe(product), MouseFilter = Control.MouseFilterEnum.Ignore, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(40, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.1f, VerticalAlignment = VerticalAlignment.Center };
        goal.AddThemeFontSizeOverride("font_size", 12); goal.AddThemeColorOverride("font_color", Muted);
        row.AddChild(goal);
        var bar = Bar(5); bar.CustomMinimumSize = new Vector2(36, 5); bar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; bar.SizeFlagsStretchRatio = 0.6f; bar.Value = _runner.FractionFor(entry, tgt);
        BarColor(bar, entry.State == EntryState.Failed ? new Color(0.77f, 0.38f, 0.29f) : entry.State == EntryState.Done ? new Color(0.37f, 0.68f, 0.35f) : Gold);
        row.AddChild(bar);
        var prog = entry.State == EntryState.Running ? _runner.Progress : "";
        var rightText = entry.State == EntryState.Failed && entry.Note != "" ? entry.Note : (prog + (left != "" ? (prog != "" ? " · " : "") + left : "")).Trim();
        var right = new Label { Text = rightText, HorizontalAlignment = HorizontalAlignment.Right, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(112, 0), MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        right.AddThemeColorOverride("font_color", entry.State == EntryState.Failed ? Salmon : Muted); right.AddThemeFontSizeOverride("font_size", 12);
        row.AddChild(right);
        var st = new Label { Text = word, MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(54, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        st.AddThemeColorOverride("font_color", col); st.AddThemeFontSizeOverride("font_size", 12); if (bold != null) st.AddThemeFontOverride("font", bold);
        row.AddChild(st);
        Button Small(string text, string tip) { var b = gs.Button(new Button { Text = text, TooltipText = tip, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(30, 24) }); b.AddThemeFontSizeOverride("font_size", 12); return b; }
        if (entry.State is EntryState.Failed or EntryState.Skipped)
        {
            var retry = Small("Retry", "Try this step again"); retry.Modulate = new Color(1f, 0.85f, 0.5f);
            retry.Pressed += () => { entry.State = EntryState.Pending; entry.Note = ""; _model.Touch(); if (_runner.State != RunnerState.Running) { PrepareRestart(); _runner.Start(); } };
            row.AddChild(retry);
        }
        else if (entry.State == EntryState.Pending && !entry.IsKeep())
        {
            var go = Small("Run", "Run from here: skip the steps before, start this one and carry on"); go.Pressed += () => _runner.RunFrom(entry); row.AddChild(go);
        }
        else row.AddChild(new Control { CustomMinimumSize = new Vector2(40, 0), MouseFilter = Control.MouseFilterEnum.Ignore });   // keep the ✕ column lined up
        var del = Small("✕", "Remove this step");
        del.Pressed += () => { var snap = _model.SnapshotFile(); if (_runner.Current == entry) _runner.Pause(); _selected.Remove(entry); _model.Remove(entry); ShowToast($"Removed '{entry.TargetName}'.", snap); };
        row.AddChild(del);

        var tip = new List<string> { $"{entry.Skill}: {entry.TargetName}  ·  {entry.Describe(product)}" };
        if (when != "") tip.Add(when);
        if (entry.Loadout != "") tip.Add("loadout " + entry.LoadoutName);
        if (entry.Extra.Count > 0) tip.Add("+" + entry.Extra.Count + " more goal" + (entry.Extra.Count == 1 ? "" : "s"));
        if (entry.Note != "") tip.Add(entry.Note);
        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = string.Join("\n", tip) };
        bool sel = _selected.Contains(entry);
        var bg = entry.State == EntryState.Running ? new Color(0.14f, 0.12f, 0.07f, 0.95f) : new Color(0.05f, 0.05f, 0.05f, 0.85f);
        var border = sel ? new Color(0.93f, 0.84f, 0.6f) : entry.State == EntryState.Failed ? new Color(0.55f, 0.29f, 0.23f) : entry.State == EntryState.Running ? new Color(0.55f, 0.43f, 0.18f) : new Color(0.22f, 0.22f, 0.22f);
        var sb = Round(bg, border, 5, 0); sb.ContentMarginLeft = 8; sb.ContentMarginRight = 6; sb.ContentMarginTop = 2; sb.ContentMarginBottom = 2;
        if (sel) sb.SetBorderWidthAll(2);
        card.AddThemeStyleboxOverride("panel", sb);
        if (entry.State is EntryState.Done or EntryState.Skipped) card.Modulate = new Color(1, 1, 1, 0.72f);
        card.AddChild(row);
        card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } mb) SelectClick(entry, mb.CtrlPressed || mb.MetaPressed, mb.ShiftPressed); };
        return card;
    }

    /// <summary>One step of the queue: skill badge, name, goal, state, a progress bar and what is left.</summary>
    private PanelContainer StepCard(QueueEntry entry, int n, string? product, string when, string left, SkillTarget? tgt, bool child = false)
    {
        var (word, col) = entry.State switch
        {
            EntryState.Running => ("Running", Gold), EntryState.Done => ("Done", Green), EntryState.Failed => ("Failed", Salmon),
            EntryState.Skipped => ("Skipped", Muted), _ => ("Waiting", Muted),
        };
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 12);
        if (child) row.AddChild(new Control { CustomMinimumSize = new Vector2(18, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        row.AddChild(Grip()); row.AddChild(Badge(entry.Skill));
        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore }; mid.AddThemeConstantOverride("separation", 4);
        var l1 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l1.AddThemeConstantOverride("separation", 8);
        var name = new Label { Text = $"{n}. {entry.TargetName}", MouseFilter = Control.MouseFilterEnum.Ignore };
        var bold = GameFont("Bold"); if (bold != null) name.AddThemeFontOverride("font", bold);
        name.AddThemeFontSizeOverride("font_size", 15);
        var chip = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        chip.AddThemeStyleboxOverride("panel", Round(new Color(0.23f, 0.20f, 0.16f), null, 10, 0));
        var chipBox = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var side in new[] { "left", "right" }) chipBox.AddThemeConstantOverride($"margin_{side}", 9);
        var chipLbl = new Label { Text = entry.Describe(product), MouseFilter = Control.MouseFilterEnum.Ignore }; chipLbl.AddThemeFontSizeOverride("font_size", 12);
        chipBox.AddChild(chipLbl); chip.AddChild(chipBox);
        var st = new Label { Text = word, MouseFilter = Control.MouseFilterEnum.Ignore }; st.AddThemeColorOverride("font_color", col); st.AddThemeFontSizeOverride("font_size", 12); if (bold != null) st.AddThemeFontOverride("font", bold);
        l1.AddChild(name); l1.AddChild(chip); l1.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore }); l1.AddChild(st);
        mid.AddChild(l1);
        var l2 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l2.AddThemeConstantOverride("separation", 10);
        var bar = Bar(7); bar.Value = _runner.FractionFor(entry, tgt);
        BarColor(bar, entry.State == EntryState.Failed ? new Color(0.77f, 0.38f, 0.29f) : entry.State == EntryState.Done ? new Color(0.37f, 0.68f, 0.35f) : Gold);
        var prog = entry.State == EntryState.Running ? _runner.Progress : entry.State == EntryState.Done ? entry.Note : "";
        var right = new Label { Text = (prog + (left != "" ? (prog != "" ? "  ·  " : "") + left : "")).Trim(), HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(130, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        right.AddThemeColorOverride("font_color", Muted); right.AddThemeFontSizeOverride("font_size", 12);
        l2.AddChild(bar); l2.AddChild(right); mid.AddChild(l2);
        var extra = new List<string>();
        if (when != "") extra.Add(when);
        if (entry.Loadout != "") extra.Add("loadout " + entry.LoadoutName);
        if (entry.Extra.Count > 0) extra.Add("+" + entry.Extra.Count + " more goal" + (entry.Extra.Count == 1 ? "" : "s"));
        if (extra.Count > 0) { var xl = new Label { Text = string.Join("  ·  ", extra), MouseFilter = Control.MouseFilterEnum.Ignore }; xl.AddThemeColorOverride("font_color", Muted); xl.AddThemeFontSizeOverride("font_size", 12); mid.AddChild(xl); }
        if (entry.Note != "" && entry.State is not EntryState.Done)
        {
            var nl = new Label { Text = entry.Note, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
            nl.AddThemeColorOverride("font_color", entry.State == EntryState.Failed ? Salmon : Muted); nl.AddThemeFontSizeOverride("font_size", 12); mid.AddChild(nl);
        }
        row.AddChild(mid);
        var gs = _ctx.GameStyle;
        if (entry.State is EntryState.Failed or EntryState.Skipped)
        {
            var retry = gs.Button(new Button { Text = "Retry", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Try this step again" });
            retry.Modulate = new Color(1f, 0.85f, 0.5f);
            retry.Pressed += () => { entry.State = EntryState.Pending; entry.Note = ""; _model.Touch(); if (_runner.State != RunnerState.Running) { PrepareRestart(); _runner.Start(); } };
            row.AddChild(retry);
        }
        else if (entry.State == EntryState.Pending && !entry.IsKeep())
        {
            var go = gs.Button(new Button { Text = "Run", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Run from here: skip the steps before, start this one and carry on" });
            go.Pressed += () => _runner.RunFrom(entry); row.AddChild(go);
        }
        var del = gs.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Remove this step" });
        del.Pressed += () => { var snap = _model.SnapshotFile(); if (_runner.Current == entry) _runner.Pause(); _selected.Remove(entry); _model.Remove(entry); ShowToast($"Removed '{entry.TargetName}'.", snap); };
        row.AddChild(del);

        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        bool sel = _selected.Contains(entry);
        var bg = entry.State == EntryState.Running ? new Color(0.14f, 0.12f, 0.07f, 0.95f) : new Color(0.05f, 0.05f, 0.05f, 0.85f);
        var border = sel ? new Color(0.93f, 0.84f, 0.6f) : entry.State == EntryState.Failed ? new Color(0.55f, 0.29f, 0.23f) : entry.State == EntryState.Running ? new Color(0.55f, 0.43f, 0.18f) : new Color(0.22f, 0.22f, 0.22f);
        var sb = Round(bg, border, 6, 0); sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 8; sb.ContentMarginBottom = 8;
        if (sel) sb.SetBorderWidthAll(2);
        card.AddThemeStyleboxOverride("panel", sb);
        if (entry.State is EntryState.Done or EntryState.Skipped) card.Modulate = new Color(1, 1, 1, 0.72f);
        card.AddChild(row);
        card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } mb) SelectClick(entry, mb.CtrlPressed || mb.MetaPressed, mb.ShiftPressed); };
        return card;
    }
}
