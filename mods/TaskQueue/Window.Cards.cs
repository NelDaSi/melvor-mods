using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: step cards, group headers, selection and the list rebuild.</summary>
internal sealed partial class QueueWindow
{
    /// <summary>Six small dots (2 x 3): the "grab here" mark. Drawn, so it does not depend on the font having a grip glyph.</summary>
    private static Control Grip()
    {
        var g = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Pass, MouseDefaultCursorShape = Control.CursorShape.Drag, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        g.AddThemeConstantOverride("h_separation", 3); g.AddThemeConstantOverride("v_separation", 3);
        for (int i = 0; i < 6; i++) g.AddChild(new ColorRect { Color = new Color(0.93f, 0.84f, 0.6f, 0.7f), CustomMinimumSize = new Vector2(3, 3), MouseFilter = Control.MouseFilterEnum.Ignore });
        return g;
    }

    private void RemoveSelected()
    {
        if (_selected.Count == 0) return;
        var snap = _model.SnapshotFile(); int cnt = _selected.Count;
        if (_runner.Current != null && _selected.Contains(_runner.Current)) _runner.Pause();
        _model.RemoveMany(_selected); _selected.Clear(); Rebuild();
        ShowToast($"Removed {cnt} step{(cnt == 1 ? "" : "s")}.", snap);
    }

    private void Rebuild()
    {
        if (_dragActive) { _dirty = true; return; }
        if (_rows.GetViewport()?.GuiGetFocusOwner() is LineEdit fe && _rows.IsAncestorOf(fe)) { _dirty = true; return; }   // renaming a group: leave the field alone until it loses focus
        _dirty = false; _cardOf.Clear();
        foreach (var c in _rows.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        if (_model.Entries.Count == 0) { var empty = new Label { Text = "The queue is empty. Pick what to do in \"Add a step\" on the right and press Add step.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; empty.AddThemeColorOverride("font_color", Muted); _rows.AddChild(empty); }
        foreach (var c in _guardRows.GetChildren()) { _guardRows.RemoveChild(c); c.QueueFree(); }
        if (_model.Guards.Count == 0) { var none = new Label { Text = "No safety rules yet. Add one below." }; none.AddThemeColorOverride("font_color", Salmon); _guardRows.AddChild(none); }
        foreach (var gd in _model.Guards.ToList())
        {
            var g2 = gd; var grow = new HBoxContainer();
            var on = _ctx.GameStyle.Button(new Button { ToggleMode = true, ButtonPressed = g2.Enabled, Text = g2.Enabled ? "On" : "Off", Modulate = g2.Enabled ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.6f, 0.5f), CustomMinimumSize = new Vector2(44, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = g2.Enabled ? "On. Click to switch it off." : "Off. Click to switch it on." });
            on.Toggled += v => { g2.Enabled = v; _model.Touch(); };
            grow.AddChild(on);
            grow.AddThemeConstantOverride("separation", 8);
            var gl = new Label { Text = g2.Verb() + " if " + g2.Describe() + ".", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0), VerticalAlignment = VerticalAlignment.Center };
            gl.AddThemeFontSizeOverride("font_size", 13); if (!g2.Enabled) gl.AddThemeColorOverride("font_color", Muted); grow.AddChild(gl);
            var del = _ctx.GameStyle.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Remove this rule" }); del.Pressed += () => _model.RemoveGuard(g2);
            grow.AddChild(del); _guardRows.AddChild(Card(grow));
        }
        _idleLabel.Text = _model.Idle == null ? "Your character stands still once the queue has finished." : $"Then {_model.Idle.Skill}: {_model.Idle.TargetName}, and keep doing it.";
        _selected.RemoveWhere(x => !_model.Entries.Contains(x));
        UpdatePane(); RefreshSummaries();
        var qleft = QueueLeftText();
        _selLabel.Text = _selected.Count == 0 ? $"Steps ({_model.Entries.Count})" + (qleft != "" ? $"  ·  {qleft}" : "") : $"{_selected.Count} selected";
        _selLabel.TooltipText = "Click a step to select it; Ctrl-click or Shift-click selects several. Drag a step to move it.\n" + ShortcutHelp;
        _selLabel.MouseFilter = Control.MouseFilterEnum.Pass;
        foreach (var b in _selBtns) { b.Disabled = _selected.Count == 0; b.Modulate = b.Disabled ? new Color(1, 1, 1, 0.4f) : Colors.White; }
        int n = 0; _heads.Clear();
        var finish = FinishTimes();
        var list = _model.Entries.ToList();
        for (int idx = 0; idx < list.Count; idx++)
        {
            var e = list[idx]; n++;
            var entry = e;
            // a run of two or more steps from one plan gets a header card above it and can be folded away
            int gs0 = idx, ge0 = idx;
            if (e.GroupId != "") { while (gs0 > 0 && list[gs0 - 1].GroupId == e.GroupId) gs0--; while (ge0 + 1 < list.Count && list[ge0 + 1].GroupId == e.GroupId) ge0++; }
            bool inGroup = e.GroupId != "";
            bool folded = inGroup && _collapsed.Contains(e.GroupId);
            if (inGroup && idx == gs0)
            {
                var members = list.GetRange(gs0, ge0 - gs0 + 1);
                var head = GroupHeader(members);
                _heads.Add((head, members)); _rows.AddChild(head);
            }
            var product = _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId)?.Product?.DisplayName.ToString();
            var tgt = _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId);
            var when = e.DescribeWhen(product);
            var est = _runner.Estimate(e, tgt);
            var left = est is double ms && e.IsOrdered() && e.State is EntryState.Pending or EntryState.Running && ms > 0 ? Pace.Format(ms) + (_compact ? "" : " left") + (finish.TryGetValue(e, out var fin) ? $" → {Clock(fin)}" : "") : "";
            _rowText[e] = $"{n}. {e.Skill}: {e.TargetName} — {e.Describe(product)}";
            var card = _compact ? StepRow(entry, n, product, when, left, tgt, inGroup) : StepCard(entry, n, product, when, left, tgt, inGroup);
            if (folded) card.Visible = false;
            // drag a step: the rest slide apart to open a gap where it will land (a selected step drags the whole selection)
            _cardOf[entry] = card;
            card.SetDragForwarding(
                Callable.From<Vector2, Variant>(pos => StartDrag(entry, card)),
                Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; PlaceGhost(card, p.Y < card.Size.Y / 2); return true; }),
                Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
            _rows.AddChild(card);
        }
        // empty room under the last step: a drop here puts the dragged step at the very end, outside any group
        var pad = new Control { Name = "tqPad", CustomMinimumSize = new Vector2(0, 90), MouseFilter = Control.MouseFilterEnum.Pass };
        pad.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; EdgeDrop(true); return true; }), Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _rows.AddChild(pad);
        if (_filter != null && _filter.Text.Trim() != "") ApplyFilter();
        FillRecent(); FillJunk(); _histDirty = true; FillHistory();
    }

    private SkillTarget? TargetOf(QueueEntry e) => _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId);

    /// <summary>The card above a plan's steps: its name, how far along it is, the time left, fold/unfold, run and remove.</summary>
    private Control GroupHeader(List<QueueEntry> m)
    {
        var gs = _ctx.GameStyle; var gid = m[0].GroupId; bool folded = _collapsed.Contains(gid);
        int done = m.Count(x => x.State == EntryState.Done);
        double frac = m.Sum(x => _runner.FractionFor(x, TargetOf(x))) / m.Count;
        double total = 0; bool unknown = false;
        foreach (var x in m.Where(x => x.State is EntryState.Pending or EntryState.Running)) { if (_runner.Estimate(x, TargetOf(x)) is double ms) total += ms; else unknown = true; }
        bool keep = m[0].GroupKeep, off = m[0].GroupOff;
        var (word, col) = off ? ("Off", Muted) : keep ? (m.Any(x => x.State == EntryState.Running) ? ("Topping up", Gold) : ("Keeping stocked", Green)) : m.Any(x => x.State == EntryState.Running) ? ("Running", Gold) : m.Any(x => x.State == EntryState.Failed) ? ("Failed", Salmon) : done == m.Count ? ("Done", Green) : done > 0 ? ("Started", Gold) : ("Waiting", Muted);

        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
        var tog = gs.Button(new Button { Text = folded ? "▶" : "▼", CustomMinimumSize = _compact ? new Vector2(28, 26) : new Vector2(34, 34), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = folded ? "Show the steps" : "Hide the steps" });
        tog.ButtonDown += () => { if (!_collapsed.Remove(gid)) _collapsed.Add(gid); _dirty = true; };   // on press, not release: the list can redraw in between and swallow the click
        row.AddChild(tog);
        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore }; mid.AddThemeConstantOverride("separation", 4);
        var l1 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l1.AddThemeConstantOverride("separation", 8);
        var name = new LineEdit { Text = m[0].GroupName == "" ? "Plan" : m[0].GroupName, Flat = true, SelectAllOnFocus = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0), TooltipText = "Click to rename the group" };
        var bold = GameFont("Bold"); if (bold != null) name.AddThemeFontOverride("font", bold); name.AddThemeFontSizeOverride("font_size", 15); name.AddThemeColorOverride("font_color", Gold);
        string gname0 = name.Text;
        void CommitName() { var t = name.Text.Trim(); if (t == "" || t == gname0) { name.Text = gname0; return; } gname0 = t; _model.RenameGroup(gid, t); }
        name.TextSubmitted += _ => { CommitName(); name.ReleaseFocus(); }; name.FocusExited += CommitName;
        var st = new Label { Text = word, MouseFilter = Control.MouseFilterEnum.Ignore }; st.AddThemeColorOverride("font_color", col); st.AddThemeFontSizeOverride("font_size", 12); if (bold != null) st.AddThemeFontOverride("font", bold);
        l1.AddChild(name); l1.AddChild(st); mid.AddChild(l1);
        var l2 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l2.AddThemeConstantOverride("separation", 10);
        var bar = Bar(7); bar.Visible = !keep; bar.Value = frac; BarColor(bar, done == m.Count ? new Color(0.37f, 0.68f, 0.35f) : Gold);
        var info = new Label { Text = keep ? $"{m.Count} step{(m.Count == 1 ? "" : "s")} kept stocked" : $"{done} of {m.Count} steps done" + (total > 0 ? $"  ·  {Pace.Format(total)}{(unknown ? "+" : "")} left" : ""), HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(190, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        info.AddThemeColorOverride("font_color", Muted); info.AddThemeFontSizeOverride("font_size", 12);
        if (_compact) { bar.CustomMinimumSize = new Vector2(70, 5); l1.AddChild(bar); l1.AddChild(info); info.CustomMinimumSize = new Vector2(0, 0); name.AddThemeFontSizeOverride("font_size", 14); }
        else { l2.AddChild(bar); l2.AddChild(info); mid.AddChild(l2); }
        row.AddChild(mid);
        var plus = gs.Button(new Button { Text = "+", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(34, 0), TooltipText = "Add a step to this group: fill in the Add form, then press its button" });
        plus.Pressed += () => { _addGroup = gid; _selected.Clear(); OpenSection(SecAdd); Rebuild(); _msg.Text = $"The next step you add goes into \"{m[0].GroupName}\"."; }; row.AddChild(plus);
        var mode = gs.Button(new Button { Text = "Keep stocked", ToggleMode = true, ButtonPressed = keep, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = "Off: the steps run once, in order.\nOn: the steps are not run in order. Whenever one of them is needed (you own less than its \"only if\" amount) the queue does it until its goal is met, then carries on." });
        if (keep) mode.Modulate = new Color(0.6f, 1f, 0.6f);
        mode.Toggled += on => { _model.SetGroupKeep(gid, on); if (on) _runner.WakeIfWaiting(); }; row.AddChild(mode);
        if (!keep) row.AddChild(RepeatButton(m));
        var onb = gs.Button(new Button { Text = off ? "Off" : "On", ToggleMode = true, ButtonPressed = !off, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(46, 0),
            Modulate = off ? new Color(1f, 0.6f, 0.5f) : new Color(0.6f, 1f, 0.6f), TooltipText = off ? "This group is switched off. Click to switch it on." : "This group is on. Click to switch it off." });
        onb.Toggled += on => { _model.SetGroupOff(gid, !on); if (on) _runner.WakeIfWaiting(); }; row.AddChild(onb);
        if (!keep && done < m.Count)
        {
            var first = m.First(x => x.State != EntryState.Done);
            var go = gs.Button(new Button { Text = "Run", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Run the plan from its first unfinished step" });
            go.Pressed += () => { PrepareRestart(); _runner.RunFrom(first); }; row.AddChild(go);
        }
        var ung = gs.Button(new Button { Text = "Ungroup", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Keep the steps, drop the group" });
        ung.Pressed += () => { var snap = _model.SnapshotFile(); _model.Ungroup(m); ShowToast("Ungrouped.", snap); }; row.AddChild(ung);
        var del = gs.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Remove the whole plan" });
        del.Pressed += () => { var snap = _model.SnapshotFile(); if (_runner.Current != null && m.Contains(_runner.Current)) _runner.Pause(); foreach (var x in m) _selected.Remove(x); _model.RemoveMany(m); ShowToast($"Removed the plan ({m.Count} steps).", snap); };
        row.AddChild(del);

        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        bool sel = m.All(_selected.Contains);
        var sb = Round(new Color(0.10f, 0.085f, 0.045f, 0.95f), sel ? new Color(0.93f, 0.84f, 0.6f) : new Color(0.50f, 0.40f, 0.18f), 6, 0);
        sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = _compact ? 3 : 8; sb.ContentMarginBottom = _compact ? 3 : 8; if (sel) sb.SetBorderWidthAll(2);
        card.AddThemeStyleboxOverride("panel", sb); card.AddChild(row);
        if (_compact) foreach (var b in row.GetChildren().OfType<Button>()) b.AddThemeFontSizeOverride("font_size", 12);
        card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) { bool same = _selected.Count == m.Count && m.All(_selected.Contains); _selected.Clear(); if (!same) foreach (var x in m) _selected.Add(x); _anchor = m[0]; Rebuild(); } };
        // dragging the header moves the whole plan; dropping something on it puts it before the plan
        card.SetDragForwarding(
            Callable.From<Vector2, Variant>(pos => { _selected.Clear(); foreach (var x in m) _selected.Add(x); _anchor = m[0]; return StartDrag(m[0], card); }),
            Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; PlaceGhost(card, true); return true; }),
            Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        return card;
    }
}
