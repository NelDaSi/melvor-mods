using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: hooks used only by the dev driver (Dev.cs / scripts/tq.sh).</summary>
internal sealed partial class QueueWindow
{
    public void DevMode(int m) { _selected.Clear(); ShowTab(m == 2 ? 1 : 0); Rebuild(); }

    public string DevGuardForm(string spec)
    {   Ensure(); // kind|value[|item search]
        var a = spec.Split('|'); _guardKind.Select(int.Parse(a[0])); _guardValue.Value = double.Parse(a[1]);
        if (a.Length > 2) { _gItemSearch.Text = a[2]; _gItemSearch.EmitSignal(LineEdit.SignalName.TextChanged, a[2]); if (_gItemPick.ItemCount > 0) _gItemPick.Select(0); }
        RefreshGuardForm(); AddGuard(); return _msg.Text == "" ? "added" : _msg.Text;
    }

    public string DevIdleForm(string spec)
    {   Ensure(); if (_targets.Count == 0 && _ctx.CurrentGame is Game g0) _targets = Skills.All(g0);
        var a = spec.Split('|');
        for (int i = 0; i < _idleSkill.ItemCount; i++) if (_idleSkill.GetItemText(i) == a[0]) _idleSkill.Select(i);
        FillIdleTargets();
        int ti = _idleShown.FindIndex(t => t.Name == a[1]); if (ti < 0) return "no target; have " + string.Join(", ", _idleShown.Select(t => t.Name));
        _idleTarget.Select(ti); SetIdle(); return _msg.Text == "" ? _idleLabel.Text : _msg.Text;
    }

    public string DevPlus(string group) { _addGroup = _model.Entries.FirstOrDefault(e => e.GroupName == group)?.GroupId; return _addGroup == null ? "no such group" : "next step goes into " + group; }

    /// <summary>When the drag ends without a drop (or after one) redraw the list so nothing stays hidden.</summary>
    private bool _peek;

    public void DevSelect(List<int> idx) { _selected.Clear(); foreach (var i in idx) _selected.Add(_model.Entries[i]); Rebuild(); }

    public string DevMetrics() => _panel == null ? "none" : $"panel size={_panel.Size} min={_panel.GetCombinedMinimumSize()} want={_size} pane2={_paneScroll.GetCombinedMinimumSize()} sel={_selLabel.GetParent<Control>().GetCombinedMinimumSize()} compact={_compact} toast={_toast.GetCombinedMinimumSize()} rows={_rows.GetCombinedMinimumSize()} pane={_addBox.GetCombinedMinimumSize()} edit={_editBox.GetCombinedMinimumSize()}";

    public string DevUndo() { if (_undoSnap == null) return "nothing to undo"; UndoLast(); return "undone"; }

    public void DevGroup() { _model.Group(_selected); }

    public void DevUngroup() { var g = _selected.FirstOrDefault()?.GroupId ?? ""; if (g != "") _model.Ungroup(_model.Entries.Where(e => e.GroupId == g).ToList()); }

    public void DevRename(string name) { var g = _selected.FirstOrDefault()?.GroupId ?? ""; if (g != "") _model.RenameGroup(g, name); }

    public string DevFold() { var g = _model.Entries.FirstOrDefault(e => e.GroupId != "")?.GroupId; if (g == null) return "no group"; if (!_collapsed.Remove(g)) _collapsed.Add(g); Rebuild(); return _collapsed.Contains(g) ? "folded" : "unfolded"; }

    /// <summary>Dev: fill the add form. Args: skill|target|rule|value|when|whenValue|ingredients(on/off). Returns the preview.</summary>
    public string DevForm(string spec, bool press)
    {
        Ensure(); if (_targets.Count == 0 && _ctx.CurrentGame is Game g0) _targets = Skills.All(g0);
        _selected.Clear(); Rebuild();
        var a = spec.Split('|');
        int si = Array.IndexOf(Skills.Names.ToArray(), a[0]); if (si < 0) return "no skill " + a[0];
        _skill.Select(si); FillTargets();
        int ti = _shownTargets.FindIndex(t => t.Name.Equals(a[1], StringComparison.OrdinalIgnoreCase)); if (ti < 0) return "no target " + a[1] + " in " + string.Join(", ", _shownTargets.Select(t => t.Name));
        _target.Select(ti); _pendingGoals.Clear(); FillRules();
        int ri = _shownRules.FindIndex(r => r.Rule.ToString().Equals(a[2], StringComparison.OrdinalIgnoreCase)); if (ri < 0) return "no rule " + a[2] + " in " + string.Join(", ", _shownRules.Select(r => r.Rule));
        _rule.Select(ri); _value.Value = double.Parse(a[3]);
        int wi = Array.FindIndex(Whens, w => w.When.ToString().Equals(a.Length > 4 ? a[4] : "Always", StringComparison.OrdinalIgnoreCase)); _when.Select(Math.Max(0, wi));
        if (a.Length > 5) _whenValue.Value = double.Parse(a[5]);
        _ingr.ButtonPressed = a.Length <= 6 || a[6] != "off"; _ingr.EmitSignal(BaseButton.SignalName.Toggled, _ingr.ButtonPressed);
        RefreshForm();
        var text = _previewLbl.Text + "\n[button: " + _addStepBtn.Text + "]";
        if (press) { AddEntry(); text += "\n" + _msg.Text; }
        return text;
    }

    /// <summary>Dev: the drag logic without a mouse. Moves step a (1-based) before/after step b, or before the first plan header when b is "h".</summary>
    public string DevMove(string a, string b, bool before)
    {
        if (!Visible) return "window not showing";
        int ia = int.Parse(a) - 1; if (ia < 0 || ia >= _model.Entries.Count) return "no such step";
        var e = _model.Entries[ia]; if (!_cardOf.TryGetValue(e, out var card)) return "no card";
        Control over;
        if (b == "h") { if (_heads.Count == 0) return "no header"; over = _heads[0].Head; }
        else { int ib = int.Parse(b) - 1; if (ib < 0 || ib >= _model.Entries.Count || !_cardOf.TryGetValue(_model.Entries[ib], out over!)) return "no such target"; }
        if (!_selected.Contains(e)) { _selected.Clear(); _selected.Add(e); }
        StartDrag(e, (PanelContainer)card); PlaceGhost(over, before); CommitDrag();
        return string.Join(" | ", _model.Entries.Select((x, i) => $"{i + 1}.{x.TargetName}"));
    }

    /// <summary>Dev: perform a real mouse drag from row a to row b (1-based) with synthetic events.</summary>
    public string DevDrag(int a, int b, bool hold = false)
    {
        var cards = _rows.GetChildren().OfType<Control>().ToList();
        if (a < 1 || b < 1 || a > cards.Count || b > cards.Count) return "no such row";
        if (!Visible || !_rows.IsVisibleInTree()) return "window not showing";
        _ = DragAsync(cards[a - 1], cards[b - 1], hold); return "dragging";
    }

    public string DevPeek(int a) { if (!Visible) return "window not showing"; var e = _model.Entries[a - 1]; if (!_cardOf.TryGetValue(e, out var card)) return "no card"; _peek = true; StartDrag(e, (PanelContainer)card); if (_ghost != null && _cardOf.TryGetValue(_model.Entries[3], out var last)) PlaceGhost(last, false); return "peeking"; }

    public string DevPeekAtEnd() { if (_ghost == null) return "no drag"; var last = _rows.GetChildren().OfType<Control>().Last(c => c.Visible && c != _ghost && c.Name != "tqPad"); PlaceGhost(last, false); _scroll.CallDeferred("set_v_scroll", 99999); return "ghost at end"; }

    public string DevGhost(bool upper) { GhostIntent(upper); return "intent=" + (_dropGroup ?? "null"); }

    public void DevPeekCommit() { _peek = false; CommitDrag(); }

    public void DevPeekEnd() { _peek = false; _dragActive = false; _ghost = null; Rebuild(); }

    private Vector2 _lastDragPos;

    public void DevDragEnd() { var vp = _rows.GetViewport(); vp.PushInput(new InputEventMouseButton { Position = _lastDragPos, GlobalPosition = _lastDragPos, ButtonIndex = MouseButton.Left, Pressed = false }, false); }

    private async System.Threading.Tasks.Task DragAsync(Control from, Control to, bool hold = false)
    {
        var tree = (SceneTree)Engine.GetMainLoop(); var vp = _rows.GetViewport();
        Vector2 C(Control c) => c.GetGlobalTransformWithCanvas() * new Vector2(60, c.Size.Y / 2);
        async System.Threading.Tasks.Task Frame() => await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        async System.Threading.Tasks.Task Move(Vector2 p) { vp.PushInput(new InputEventMouseMotion { Position = p, GlobalPosition = p, ButtonMask = MouseButtonMask.Left }, false); await Frame(); }
        var f = C(from); var t = C(to);
        vp.PushInput(new InputEventMouseMotion { Position = f, GlobalPosition = f }, false); await Frame();
        vp.PushInput(new InputEventMouseButton { Position = f, GlobalPosition = f, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left }, false); await Frame();
        for (int i = 1; i <= 10; i++) await Move(f.Lerp(t, i / 10f));
        _lastDragPos = t; if (hold) return;
        vp.PushInput(new InputEventMouseButton { Position = t, GlobalPosition = t, ButtonIndex = MouseButton.Left, Pressed = false }, false);
    }
}
