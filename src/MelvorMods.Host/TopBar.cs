using Godot;

namespace MelvorMods.Host;

/// <summary>
/// Buttons for windows pinned to the header navigation bar while a character is open, a "Mods" entry in the game's Esc (pause) menu,
/// and a Mods button in the top-right row of the character-selection page.
/// </summary>
internal sealed class TopBar
{
    private readonly WindowRegistry _reg;
    private readonly Dictionary<ModWindow, Button> _inBar = new();
    private Button? _menuBtn;
    private Node? _nav;
    private int _frames;
    private bool _dirty = true;
    private bool _hadGame;

    private readonly Func<bool> _updateAvailable;
    private Control? _badge;

    public TopBar(WindowRegistry reg, Func<bool> updateAvailable) { _reg = reg; _updateAvailable = updateAvailable; reg.Changed += () => _dirty = true; }

    /// <summary>A small gold dot on the Esc menu's Mods button while an update is waiting.</summary>
    private void UpdateBadge()
    {
        bool want = _updateAvailable() && Alive(_menuBtn);
        if (!want) { if (_badge != null && GodotObject.IsInstanceValid(_badge)) { _badge.GetParent()?.RemoveChild(_badge); _badge.QueueFree(); } _badge = null; return; }
        if (_badge != null && GodotObject.IsInstanceValid(_badge) && _badge.GetParent() == _menuBtn) return;
        var dot = new Panel { CustomMinimumSize = new Vector2(12, 12), Size = new Vector2(12, 12), MouseFilter = Control.MouseFilterEnum.Ignore };
        var sb = new StyleBoxFlat { BgColor = new Color(0.95f, 0.78f, 0.25f), BorderColor = new Color(0.1f, 0.08f, 0.03f) };
        sb.SetCornerRadiusAll(6); sb.SetBorderWidthAll(2); dot.AddThemeStyleboxOverride("panel", sb);
        dot.Position = new Vector2(Math.Max(_menuBtn!.Size.X, _menuBtn.CustomMinimumSize.X) - 18, 6);
        _menuBtn.AddChild(dot); _badge = dot;
    }

    public void Frame()
    {
        if (++_frames % 20 != 0) return;
        bool game = GameLocator.Current != null;
        var nav = game ? FindNav() : null;
        if (nav != _nav || game != _hadGame) { _inBar.Clear(); _nav = nav; _hadGame = game; _dirty = true; }
        UpdateSelectScreen(game);
        if (!game) _menuBtn = null; else SyncMenu();
        UpdateBadge();
        if (game && nav == null) return; // game is open but the header is not built yet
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

    /// <summary>Header button in the game's navigation style: icon over a small label, no frame until hovered.</summary>
    private static Button MakeNav(ModWindow w)
    {
        var b = new Button { CustomMinimumSize = new Vector2(68, 52), FocusMode = Control.FocusModeEnum.None, TooltipText = w.Title + (w.Chord.IsNone ? "" : $" ({w.KeyLabel})"), Flat = false };
        FillNav(b, w.Title);
        var win = w; b.Pressed += () => { HideTip(); win.Toggle(); };
        var tipText = w.Chord.IsNone ? "" : $"Hotkey: {w.KeyLabel}";
        if (GameStyle.AttachGameTooltip(b, w.Title, tipText)) b.TooltipText = "";
        else { b.MouseEntered += () => ShowTip(b, w.Title + (w.Chord.IsNone ? "" : $"\nHotkey: {w.KeyLabel}")); b.MouseExited += HideTip; }
        return b;
    }

    /// <summary>The icon-over-label look of the game's header buttons.</summary>
    private static void FillNav(Button b, string title)
    {
        GameStyle.NavButton(b);
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        col.AddThemeConstantOverride("separation", 2);
        var icon = new TextureRect { CustomMinimumSize = new Vector2(24, 24), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        if (ResourceLoader.Exists("res://Assets/Icons/Milestones.png")) icon.Texture = GD.Load<Texture2D>("res://Assets/Icons/Milestones.png");
        var label = new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", 14);
        col.AddChild(icon); col.AddChild(label); b.AddChild(col);
    }

    /// <summary>"Mods" entry in the game's Esc (pause) menu, right after Settings. Opens the Mods window, which lists every mod window.</summary>
    private void SyncMenu()
    {
        if (Alive(_menuBtn)) return;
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

    private static CanvasLayer? _tipLayer;

    private static void HideTip() { if (_tipLayer != null && GodotObject.IsInstanceValid(_tipLayer)) _tipLayer.Visible = false; }

    /// <summary>Tooltip in the game's tooltip style, below the button like the game's own nav tooltips.</summary>
    private static void ShowTip(Control anchor, string text)
    {
        if (_tipLayer != null && GodotObject.IsInstanceValid(_tipLayer)) { _tipLayer.GetParent()?.RemoveChild(_tipLayer); _tipLayer.QueueFree(); }
        _tipLayer = new CanvasLayer { Layer = 95, Name = "MelvorModsTooltip" };
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", GameStyle.Tooltip());
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 4);
        var lines = text.Split('\n', 2);
        var t = new Label { Text = lines[0], MouseFilter = Control.MouseFilterEnum.Ignore }; t.AddThemeFontSizeOverride("font_size", 18);
        if (ResourceLoader.Exists("res://Assets/Fonts/Default/Static/Default_Bold.ttf")) t.AddThemeFontOverride("font", ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Bold.ttf"));
        col.AddChild(t);
        var d = new Label { Text = lines.Length > 1 ? lines[1] : "", MouseFilter = Control.MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(260, 0) };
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
        var windows = _reg.Windows.Where(x => x.TopBar && x.Id != "host/Mods").ToList();
        foreach (var w in windows.Where(x => x.Pinned))                  // pinned windows get a button in the header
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

    private Button? _selBtn;

    /// <summary>
    /// Character-selection page (no character open yet): a Mods button inside the page's own top-right row, just before Logout, in the
    /// same frameless style as the volume, settings and menu buttons next to it. Removed again once a character is open.
    /// </summary>
    private void UpdateSelectScreen(bool game)
    {
        if (game) { DropSelectButton(); return; }
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        if (!Alive(_selLabel)) _selLabel = FindText<Label>(root, "Character Selection");
        if (!Alive(_logout)) _logout = FindText<Button>(root, "Logout");
        bool onSelect = Alive(_selLabel) && _selLabel!.IsVisibleInTree() && Alive(_logout) && _logout!.IsVisibleInTree();
        if (!onSelect) { DropSelectButton(); return; }
        var row = _logout!.GetParent();
        if (row == null) return;
        if (_selBtn != null && GodotObject.IsInstanceValid(_selBtn) && _selBtn.GetParent() == row) return;
        DropSelectButton();
        var b = new Button { Text = "Mods", CustomMinimumSize = new Vector2(60, 40), FocusMode = Control.FocusModeEnum.None, TooltipText = "Mod windows and settings" };
        GameStyle.NavButton(b);
        b.AddThemeFontSizeOverride("font_size", 18);
        if (_logout.GetThemeFont("font") is Font f) b.AddThemeFontOverride("font", f);
        b.Pressed += () => { if (_reg.TryGet("host/Mods", out var w)) w.Toggle(); };
        row.AddChild(b); row.MoveChild(b, _logout.GetIndex());
        _selBtn = b;
    }

    private void DropSelectButton()
    {
        if (_selBtn != null && GodotObject.IsInstanceValid(_selBtn)) { _selBtn.GetParent()?.RemoveChild(_selBtn); _selBtn.QueueFree(); }
        _selBtn = null;
    }
}
