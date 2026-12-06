using Godot;

namespace MelvorMods.Host;

/// <summary>
/// Buttons for windows registered with topBarButton: inside the game's header navigation bar while a character is open,
/// and as a floating button in the top-right corner on the save-selection screen (no character yet).
/// </summary>
internal sealed class TopBar
{
    private readonly WindowRegistry _reg;
    private readonly Dictionary<ModWindow, Button> _inBar = new();
    private Node? _nav;
    private CanvasLayer? _floatLayer;
    private HBoxContainer? _floatRow;
    private int _frames;
    private bool _dirty = true;
    private bool _hadGame;
    private Button? _menuBtn;

    /// <summary>"Mods" entry in the game's Menu (hamburger) popup, right after Settings.</summary>
    private void SyncMenu()
    {
        if (_menuBtn != null && GodotObject.IsInstanceValid(_menuBtn) && _menuBtn.IsInsideTree()) return;
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        // the pause menu's button column; other buttons elsewhere in the game share the name "SettingsButton"
        var skip = root.FindChild("SkipOnboardingButton", true, false) as Button;
        var anchor = skip?.GetParent()?.GetNodeOrNull<Button>("SettingsButton") ?? skip;
        var box = anchor?.GetParent();
        if (anchor == null || box == null || !_reg.TryGet("host/Mods", out var w)) return;
        var b = new Button { Text = "Mods", CustomMinimumSize = anchor.CustomMinimumSize, SizeFlagsHorizontal = anchor.SizeFlagsHorizontal, FocusMode = anchor.FocusMode };
        foreach (var st in new[] { "normal", "hover", "pressed", "focus", "disabled" }) { var sb = anchor.GetThemeStylebox(st); if (sb != null) b.AddThemeStyleboxOverride(st, sb); }
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" }) b.AddThemeColorOverride(c, anchor.GetThemeColor(c));
        b.AddThemeFontSizeOverride("font_size", anchor.GetThemeFontSize("font_size"));
        var f = anchor.GetThemeFont("font"); if (f != null) b.AddThemeFontOverride("font", f);
        b.Pressed += () => w.Toggle();
        box.AddChild(b); box.MoveChild(b, anchor.GetIndex() + 1);
        _menuBtn = b;
    }

    public TopBar(WindowRegistry reg) { _reg = reg; reg.Changed += () => _dirty = true; }

    public void Frame()
    {
        if (++_frames % 20 != 0) return;
        bool game = GameLocator.Current != null;
        var nav = game ? FindNav() : null;
        if (nav != _nav || game != _hadGame) { _inBar.Clear(); _nav = nav; _hadGame = game; _dirty = true; }
        if (!game && _menuBtn != null) { _menuBtn = null; _dirty = true; }
        UpdateFloating(game);
        if (game && nav == null) return; // game is open but the header is not built yet
        if (game) SyncMenu();
        if (!_dirty && (nav == null || _inBar.Values.All(b => GodotObject.IsInstanceValid(b) && b.IsInsideTree()))) return;
        _dirty = false;
        SyncBar(nav);
    }

    private static Node? FindNav()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var view = root.FindChild("GameView", true, false);
        return view?.FindChild("NavigationContainer", true, false);
    }

    private static Button Make(ModWindow w, float height)
    {
        var b = new Button { Text = w.Title, CustomMinimumSize = new Vector2(0, height), FocusMode = Control.FocusModeEnum.None, TooltipText = w.Title + (w.Chord.IsNone ? "" : $" ({w.KeyLabel})") };
        GameStyle.Style(b);
        var win = w;
        b.Pressed += () => win.Toggle();
        return b;
    }

    /// <summary>Header button in the game's navigation style: icon over a small label, no frame until hovered.</summary>
    private static Button MakeNav(ModWindow w)
    {
        var b = new Button { CustomMinimumSize = new Vector2(68, 52), FocusMode = Control.FocusModeEnum.None, TooltipText = w.Title + (w.Chord.IsNone ? "" : $" ({w.KeyLabel})"), Flat = false };
        GameStyle.NavButton(b);
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        col.AddThemeConstantOverride("separation", 2);
        var icon = new TextureRect { CustomMinimumSize = new Vector2(24, 24), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        if (ResourceLoader.Exists("res://Assets/Icons/Milestones.png")) icon.Texture = GD.Load<Texture2D>("res://Assets/Icons/Milestones.png");
        var label = new Label { Text = w.Title, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", 14);
        col.AddChild(icon); col.AddChild(label); b.AddChild(col);
        var win = w; b.Pressed += () => { HideTip(); win.Toggle(); };
        b.MouseEntered += () => ShowTip(b, win);
        b.MouseExited += HideTip;
        return b;
    }

    private static CanvasLayer? _tipLayer;

    private static void HideTip() { if (_tipLayer != null && GodotObject.IsInstanceValid(_tipLayer)) _tipLayer.Visible = false; }

    /// <summary>Tooltip in the game's tooltip style, below the button like the game's own nav tooltips.</summary>
    private static void ShowTip(Control anchor, ModWindow w)
    {
        if (_tipLayer != null && GodotObject.IsInstanceValid(_tipLayer)) { _tipLayer.GetParent()?.RemoveChild(_tipLayer); _tipLayer.QueueFree(); }
        _tipLayer = new CanvasLayer { Layer = 95, Name = "MelvorModsTooltip" };
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", GameStyle.Tooltip());
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 4);
        var t = new Label { Text = w.Title, MouseFilter = Control.MouseFilterEnum.Ignore }; t.AddThemeFontSizeOverride("font_size", 18);
        col.AddChild(t);
        var d = new Label { Text = "Queue skilling and combat tasks and run them in order." + (w.Chord.IsNone ? "" : $"\nHotkey: {w.KeyLabel}"), MouseFilter = Control.MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(260, 0) };
        d.AddThemeFontSizeOverride("font_size", 14); d.AddThemeColorOverride("font_color", new Color(0.8f, 0.8f, 0.8f));
        col.AddChild(d); p.AddChild(col); _tipLayer.AddChild(p);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_tipLayer);
        var vp = anchor.GetViewportRect().Size;
        var r = anchor.GetGlobalRect();
        p.Position = new Vector2(Math.Min(r.Position.X, vp.X - 320), r.End.Y + 4);
    }

    private void SyncBar(Node? nav)
    {
        foreach (var b in _inBar.Values) if (GodotObject.IsInstanceValid(b)) { b.GetParent()?.RemoveChild(b); b.QueueFree(); }
        _inBar.Clear();
        if (nav == null) return;
        foreach (var w in _reg.Windows.Where(x => x.TopBar && x.Id != "host/Mods"))
        { var b = MakeNav(w); nav.AddChild(b); _inBar[w] = b; }
    }

    private Label? _selLabel;
    private Button? _logout;

    private static T? FindText<T>(Node n, string text) where T : Control
    {
        if (n is T c && (c is Label l ? l.Text : c is Button b ? b.Text : null) == text) return c;
        foreach (var ch in n.GetChildren()) { var r = FindText<T>(ch, text); if (r != null) return r; }
        return null;
    }

    private static bool Alive(Control? c) => c != null && GodotObject.IsInstanceValid(c) && c.IsInsideTree();

    /// <summary>Floating Mods button: only on the character-selection page, just left of the Logout button.</summary>
    private void UpdateFloating(bool game)
    {
        if (_floatLayer == null || !GodotObject.IsInstanceValid(_floatLayer))
        {
            _floatLayer = new CanvasLayer { Layer = 90, Name = "MelvorModsTopBar" };
            _floatRow = new HBoxContainer { Visible = false };
            _floatLayer.AddChild(_floatRow);
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_floatLayer);
            _dirty = true;
        }
        if (_dirty)
        {
            foreach (var c in _floatRow!.GetChildren()) { _floatRow.RemoveChild(c); c.QueueFree(); }
            if (_reg.TryGet("host/Mods", out var w)) _floatRow.AddChild(Make(w, 36));
        }
        bool show = false;
        if (!game)
        {
            var root = ((SceneTree)Engine.GetMainLoop()).Root;
            if (!Alive(_selLabel)) _selLabel = FindText<Label>(root, "Character Selection");
            if (!Alive(_logout)) _logout = FindText<Button>(root, "Logout");
            show = Alive(_selLabel) && _selLabel!.IsVisibleInTree() && Alive(_logout) && _logout!.IsVisibleInTree();
            if (show)
            {
                var r = _logout!.GetGlobalRect(); var size = _floatRow!.GetCombinedMinimumSize();
                _floatRow.Position = new Vector2(r.Position.X - size.X - 10, r.Position.Y + (r.Size.Y - size.Y) / 2);
            }
        }
        _floatRow!.Visible = show;
    }
}
