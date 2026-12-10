using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: keyboard shortcuts, scrolling to the running step, the queue's total time and the safety chip.</summary>
internal sealed partial class QueueWindow
{
    public const string ShortcutHelp = "Keys: Del remove · Ctrl+A all · Ctrl+C / Ctrl+V copy / paste · Ctrl+D duplicate · Ctrl+↑ / Ctrl+↓ move · Ctrl+Z undo · Esc clear selection";

    private readonly Dictionary<Key, bool> _keyDown = new();
    private QueueEntry? _scrollTarget;
    private int _scrollTries;
    private Button _safetyChip = null!;

    /// <summary>True once per press (polled every frame, like the host's hotkeys).</summary>
    private bool Pressed(Key k)
    {
        bool now = Input.IsKeyPressed(k), was = _keyDown.GetValueOrDefault(k);
        _keyDown[k] = now; return now && !was;
    }

    /// <summary>Shortcuts while the window is open; ignored while typing in a text box (names, search, amounts).</summary>
    private void HandleKeys()
    {
        var focus = _panel?.GetViewport()?.GuiGetFocusOwner();
        bool typing = focus is LineEdit or TextEdit;
        bool ctrl = Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Meta);
        // poll every key each frame so a key held while typing does not fire when the box loses focus
        bool del = Pressed(Key.Delete), a = Pressed(Key.A), c = Pressed(Key.C), v = Pressed(Key.V), d = Pressed(Key.D), z = Pressed(Key.Z), up = Pressed(Key.Up), down = Pressed(Key.Down), esc = Pressed(Key.Escape);
        if (typing || _dragActive) return;
        if (del && _selected.Count > 0) RemoveSelected();
        else if (ctrl && a) { _selected.Clear(); foreach (var e in _model.Entries) _selected.Add(e); Rebuild(); }
        else if (ctrl && c && _selected.Count > 0) CopySteps();
        else if (ctrl && v) PasteSteps();
        else if (ctrl && d && _selected.Count > 0) { var snap = _model.SnapshotFile(); var cp = _model.Duplicate(_selected); _selected.Clear(); foreach (var e in cp) _selected.Add(e); Rebuild(); if (cp.Count > 0) ShowToast($"Duplicated {cp.Count} step{(cp.Count == 1 ? "" : "s")}.", snap); }
        else if (ctrl && z) { if (_undoSnap != null) UndoLast(); }
        else if (ctrl && (up || down) && _selected.Count > 0) _model.MoveMany(_selected, up ? -1 : 1);
        else if (esc && (_selected.Count > 0 || _addGroup != null)) { _selected.Clear(); _addGroup = null; Rebuild(); }
    }

    /// <summary>Scroll the list so the running step (or the given one) is in view, once its card has been laid out.</summary>
    public void ScrollToRunning(QueueEntry? e = null)
    {
        _scrollTarget = e ?? _runner.Current ?? _model.Entries.FirstOrDefault(x => x.State is EntryState.Running or EntryState.Pending);
        _scrollTries = 0;
    }

    private void PollScroll()
    {
        if (_scrollTarget == null) return;
        if (++_scrollTries > 30) { _scrollTarget = null; return; }
        if (!_cardOf.TryGetValue(_scrollTarget, out var card) || !GodotObject.IsInstanceValid(card) || card.Size.Y <= 0) return;
        if (!card.Visible) { _scrollTarget = null; return; }   // folded away in a group
        _scroll.EnsureControlVisible(card); _scrollTarget = null;
    }

    /// <summary>"~8h 20m" for the steps still to run (estimated ones only; "+" when some cannot be estimated yet).</summary>
    private string QueueLeftText()
    {
        double total = 0; bool unknown = false;
        foreach (var e in _model.Entries)
        {
            if (!e.IsOrdered() || e.State is not (EntryState.Pending or EntryState.Running)) continue;
            if (_runner.Estimate(e, TargetOf(e)) is double ms) total += ms; else unknown = true;
        }
        if (total <= 0) return "";
        var at = unknown ? "" : QueueDoneAt();
        return $"~{Pace.Format(total)}{(unknown ? "+" : "")}" + (at != "" ? $" (done {at})" : "");
    }

    /// <summary>The header chip: how many safety rules are on; red when a fight is queued with none.</summary>
    private void RefreshSafetyChip()
    {
        if (_safetyChip == null) return;
        int on = _model.Guards.Count(g => g.Enabled);
        bool fights = _model.Entries.Any(e => e.Skill == "Combat" && e.State is EntryState.Pending or EntryState.Running);
        _safetyChip.Text = on == 0 ? "Safety: off" : $"Safety: {on} on";
        _safetyChip.Modulate = on > 0 ? new Color(0.7f, 1f, 0.7f) : fights ? new Color(1f, 0.6f, 0.5f) : new Color(0.8f, 0.8f, 0.8f);
        _safetyChip.TooltipText = on == 0
            ? (fights ? "A fight is queued but no safety rule is on. Click to add one (for example: pause when HP drops below 40%)." : "No safety rules are on. Click to see or add them.")
            : string.Join("\n", _model.Guards.Where(g => g.Enabled).Select(g => g.Verb() + " if " + g.Describe())) + "\n\nClick to change them.";
    }
}
