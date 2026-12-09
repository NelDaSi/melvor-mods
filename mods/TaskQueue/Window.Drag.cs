using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: drag to reorder.</summary>
internal sealed partial class QueueWindow
{
    private ScrollContainer _scroll = null!;

    private string? _dropGroup;   // the group the hovered spot belongs to ("" = outside any group); null = no hint

    private bool _dragActive;

    private List<QueueEntry> _dragSet = new();

    private PanelContainer? _ghost;

    private int _ghostVersion;

    private readonly Dictionary<QueueEntry, Control> _cardOf = new();

    private readonly HashSet<string> _collapsed = new();

    private readonly List<(Control Head, List<QueueEntry> Members)> _heads = new();

    private readonly Dictionary<QueueEntry, string> _rowText = new();

    private Variant StartDrag(QueueEntry entry, PanelContainer card)
    {
        if (!_selected.Contains(entry)) { _selected.Clear(); _selected.Add(entry); _anchor = entry; }
        _dragSet = _model.Entries.Where(_selected.Contains).ToList(); _dropGroup = null;
        int n = _dragSet.Count;
        // no cursor tag: the gap in the list already shows what is being moved (Godot needs a preview control to hide its default one)
        card.SetDragPreview(new Control { MouseFilter = Control.MouseFilterEnum.Ignore });

        // the dragged cards leave the list; a gap of the same size takes their place and follows the cursor
        var cards = _dragSet.Where(_cardOf.ContainsKey).Select(e => _cardOf[e]).ToList();
        float h = cards.Sum(c => c.Size.Y) + 5 * Math.Max(0, cards.Count - 1);
        var gap = new StyleBoxFlat { BgColor = new Color(1f, 0.82f, 0.3f, 0.10f), BorderColor = new Color(1f, 0.82f, 0.3f, 0.8f), CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3 };
        gap.SetBorderWidthAll(2);
        _ghost = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, h) };
        _ghost.AddThemeStyleboxOverride("panel", gap);
        // the gap shows what is being moved as copies of the cards themselves (a whole group shows its header too)
        var gv = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0.92f) }; gv.AddThemeConstantOverride("separation", 5);
        void AddCopy(Control src)
        {
            if (src.Size.Y < 1) return;
            var copy = (Control)src.Duplicate(0);
            copy.Visible = true; copy.CustomMinimumSize = new Vector2(0, src.Size.Y); copy.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            void Quiet(Node n) { if (n is Control c) c.MouseFilter = Control.MouseFilterEnum.Ignore; foreach (var k in n.GetChildren()) Quiet(k); }
            Quiet(copy); gv.AddChild(copy);
        }
        foreach (var (head, members) in _heads) if (members.All(_dragSet.Contains) && head.Visible) AddCopy(head);
        foreach (var c in cards) AddCopy(c);
        _ghost.AddChild(gv);
        _ghost.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; GhostIntent(p.Y < (_ghost?.Size.Y ?? 0) / 2); return true; }), Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _rows.AddChild(_ghost); _rows.MoveChild(_ghost, cards.Count > 0 ? cards[0].GetIndex() : 0);
        foreach (var c in cards) c.Visible = false;
        foreach (var (head, members) in _heads) if (members.All(_dragSet.Contains)) head.Visible = false;
        var edgeCan = Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; EdgeDrop(); return true; });
        _rows.SetDragForwarding(default, edgeCan, Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _scroll.SetDragForwarding(default, edgeCan, Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _dragActive = true;
        _ = EndDragWatch();
        return Variant.From(0);
    }

    /// <summary>Move the gap next to the hovered card and slide the other cards to their new places.</summary>
    private async void PlaceGhost(Control over, bool before)
    {
        if (_ghost == null || over == _ghost || !over.Visible) return;
        _dropGroup = _cardOf.FirstOrDefault(kv => kv.Value == over).Key?.GroupId ?? "";
        int ci = over.GetIndex(), gi = _ghost.GetIndex();
        int to = (before ? ci : ci + 1); if (gi < ci) to--;
        if (to == gi) return;
        var old = _rows.GetChildren().OfType<Control>().Where(c => c.Visible).ToDictionary(c => c, c => c.Position.Y);
        int version = ++_ghostVersion;
        _rows.MoveChild(_ghost, to);
        await _rows.ToSignal((SceneTree)Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
        if (version != _ghostVersion) return;
        foreach (var (c, oldY) in old)
        {
            if (!GodotObject.IsInstanceValid(c)) continue;
            float newY = c.Position.Y; if (Math.Abs(oldY - newY) < 1) continue;
            c.Position = new Vector2(c.Position.X, oldY);
            var tw = c.CreateTween(); tw.TweenProperty(c, "position:y", newY, 0.14).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
    }

    private void CommitDrag()
    {
        if (!_dragActive || _ghost == null) return;
        var entryCards = _cardOf.Values.ToHashSet(); var dragCards = _dragSet.Where(_cardOf.ContainsKey).Select(e => _cardOf[e]).ToHashSet();
        int at = _rows.GetChildren().OfType<Control>().TakeWhile(c => c != _ghost).Count(c => entryCards.Contains(c) && !dragCards.Contains(c));
        var set = _dragSet; _dragActive = false; _ghost = null;
        _model.MoveToIndex(set, at, _dropGroup);
        Rebuild();
    }

    /// <summary>Hovering the gap itself: its upper half belongs to what is above it, its lower half to what is below it (so the bottom of an expanded last group can be left).</summary>
    private void GhostIntent(bool upper)
    {
        if (_ghost == null) return;
        var cs = _rows.GetChildren().OfType<Control>().Where(c => c.Visible && c.Name != "tqPad").ToList(); int gi = cs.IndexOf(_ghost); if (gi < 0) return;
        string GroupOf(Control? c, bool below)
        {
            if (c == null) return "";
            var e = _cardOf.FirstOrDefault(kv => kv.Value == c).Key; if (e != null) return e.GroupId;
            var h = _heads.FirstOrDefault(x => x.Head == c);
            if (h.Members != null && !below && !_collapsed.Contains(h.Members[0].GroupId)) return h.Members[0].GroupId;   // right under an open group's header = inside it
            return "";
        }
        _dropGroup = upper ? GroupOf(gi > 0 ? cs[gi - 1] : null, false) : GroupOf(gi + 1 < cs.Count ? cs[gi + 1] : null, true);
    }

    /// <summary>While dragging: above the first card / below the last card puts the gap at the very top / bottom.</summary>
    private void EdgeDrop(bool forceEnd = false)
    {
        if (_ghost == null) return;
        var cs = _rows.GetChildren().OfType<Control>().Where(c => c.Visible && c != _ghost && c.Name != "tqPad").ToList(); if (cs.Count == 0) return;
        float my = _rows.GetGlobalMousePosition().Y;
        var first = cs[0]; var last = cs[^1];
        if (forceEnd) { PlaceGhost(last, false); _dropGroup = ""; }
        else if (my < first.GetGlobalRect().GetCenter().Y) { PlaceGhost(first, true); _dropGroup = ""; }
        else if (my > last.GetGlobalRect().GetCenter().Y) { PlaceGhost(last, false); _dropGroup = ""; }
    }

    /// <summary>While dragging: near the top or bottom edge of the list it scrolls, so every place can be reached.</summary>
    private void DragAutoScroll()
    {
        if (_scroll == null || !GodotObject.IsInstanceValid(_scroll)) return;
        var r = _scroll.GetGlobalRect(); var m = _scroll.GetGlobalMousePosition();
        if (m.X < r.Position.X || m.X > r.End.X) return;
        const float zone = 60f; int step = 0;
        if (m.Y < r.Position.Y + zone) step = -(int)Math.Clamp((r.Position.Y + zone - m.Y) / 4f + 4, 4, 28);
        else if (m.Y > r.End.Y - zone) step = (int)Math.Clamp((m.Y - (r.End.Y - zone)) / 4f + 4, 4, 28);
        if (step == 0) return;
        _scroll.ScrollVertical += step;
        EdgeDrop();
    }

    private async System.Threading.Tasks.Task EndDragWatch()
    {
        if (_peek) return;
        var tree = (SceneTree)Engine.GetMainLoop();
        await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 7200 && GodotObject.IsInstanceValid(_rows) && _rows.GetViewport().GuiIsDragging(); i++) { await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame); if (_dragActive) DragAutoScroll(); }
        _dragActive = false; _ghost = null;
        if (GodotObject.IsInstanceValid(_rows)) Rebuild();
    }

    private void SelectClick(QueueEntry e, bool toggle, bool range)
    {
        if (range && _anchor != null && _model.Entries.Contains(_anchor))
        {
            int a = _model.Entries.IndexOf(_anchor), b = _model.Entries.IndexOf(e);
            if (!toggle) _selected.Clear();
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) _selected.Add(_model.Entries[i]);
        }
        else if (toggle) { if (!_selected.Remove(e)) _selected.Add(e); _anchor = e; }
        else { bool only = _selected.Count == 1 && _selected.Contains(e); _selected.Clear(); if (!only) _selected.Add(e); _anchor = e; }
        Rebuild();
    }
}
