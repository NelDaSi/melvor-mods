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
    private MenuButton? _modsDrop;
    private Node? _nav;
    private int _frames;
    private bool _dirty = true;
    private bool _hadGame;

    private readonly Func<bool> _updateAvailable;
    private Control? _badge;

    public TopBar(WindowRegistry reg, Func<bool> updateAvailable) { _reg = reg; _updateAvailable = updateAvailable; reg.Changed += () => _dirty = true; }

    /// <summary>A small gold dot on the header's Mods button while an update is waiting.</summary>
    private void UpdateBadge()
    {
        bool want = _updateAvailable() && _modsDrop != null && GodotObject.IsInstanceValid(_modsDrop) && _modsDrop.IsInsideTree();
        if (!want) { if (_badge != null && GodotObject.IsInstanceValid(_badge)) { _badge.GetParent()?.RemoveChild(_badge); _badge.QueueFree(); } _badge = null; return; }
        if (_badge != null && GodotObject.IsInstanceValid(_badge) && _badge.GetParent() == _modsDrop) return;
        var dot = new Panel { CustomMinimumSize = new Vector2(12, 12), Size = new Vector2(12, 12), MouseFilter = Control.MouseFilterEnum.Ignore };
        var sb = new StyleBoxFlat { BgColor = new Color(0.95f, 0.78f, 0.25f), BorderColor = new Color(0.1f, 0.08f, 0.03f) };
        sb.SetCornerRadiusAll(6); sb.SetBorderWidthAll(2); dot.AddThemeStyleboxOverride("panel", sb);
        dot.Position = new Vector2(_modsDrop!.CustomMinimumSize.X - 18, 4);
        _modsDrop.AddChild(dot); _badge = dot;
    }

    public void Frame()
    {
        if (++_frames % 20 != 0) return;
        bool game = GameLocator.Current != null;
        var nav = game ? FindNav() : null;
        if (nav != _nav || game != _hadGame) { _inBar.Clear(); _nav = nav; _hadGame = game; _dirty = true; }
        UpdateSelectScreen(game);
        UpdateBadge();
        if (game && nav == null) return; // game is open but the header is not built yet
        if (!_dirty && (nav == null || (_inBar.Values.All(b => GodotObject.IsInstanceValid(b) && b.IsInsideTree()) && (_modsDrop == null || (GodotObject.IsInstanceValid(_modsDrop) && _modsDrop.IsInsideTree()))))) return;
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

    /// <summary>One "Mods" button for the header: opens a list of every mod window, so the bar does not grow with each mod.</summary>
    /// <summary>Dev control channel: open the Mods dropdown as if it had been clicked.</summary>
    public string OpenModsMenu()
    {
        if (_modsDrop == null || !GodotObject.IsInstanceValid(_modsDrop) || !_modsDrop.IsInsideTree()) return "no Mods button in the top bar";
        _modsDrop.ShowPopup(); return "opened";
    }

    /// <summary>Dev control channel: save the open Mods dropdown's own image (popups are separate windows, so a game screenshot does not include them).</summary>
    public string SaveModsMenuImage(string path)
    {
        if (_modsDrop == null || !GodotObject.IsInstanceValid(_modsDrop)) return "no Mods button";
        var pop = _modsDrop.GetPopup();
        if (!pop.Visible) return "the Mods dropdown is not open";
        var err = pop.GetTexture().GetImage().SavePng(path);
        return err == Error.Ok ? "saved " + path : "failed: " + err;
    }

    private MenuButton MakeModsDropdown()
    {
        var b = new MenuButton { CustomMinimumSize = new Vector2(68, 52), FocusMode = Control.FocusModeEnum.None, Flat = false };
        FillNav(b, "Mods");
        var pop = b.GetPopup();
        GameStyle.PopupStyle(pop);
        pop.AboutToPopup += () =>
        {
            HideTip(); pop.Clear(); int i = 0;
            foreach (var w in _reg.Windows.Where(x => x.TopBar && x.Id != "host/Mods")) pop.AddItem(w.Title + (w.Chord.IsNone ? "" : $"    {w.KeyLabel}"), i++);
            if (i == 0) pop.AddItem("No mod windows", 0);
            if (_reg.TryGet("host/Mods", out _)) { pop.AddSeparator(); pop.AddItem(_updateAvailable() ? "Mod settings…  (update available)" : "Mod settings…", 1000); }
        };
        pop.IdPressed += id =>
        {
            if (id == 1000) { if (_reg.TryGet("host/Mods", out var m)) m.Toggle(); return; }
            var list = _reg.Windows.Where(x => x.TopBar && x.Id != "host/Mods").ToList();
            if (id >= 0 && id < list.Count) list[(int)id].Toggle();
        };
        if (!GameStyle.AttachGameTooltip(b, "Mods", "Open a mod window")) { b.MouseEntered += () => ShowTip(b, "Mods\nOpen a mod window"); b.MouseExited += HideTip; }
        return b;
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
        if (_modsDrop != null && GodotObject.IsInstanceValid(_modsDrop)) { _modsDrop.GetParent()?.RemoveChild(_modsDrop); _modsDrop.QueueFree(); }
        _modsDrop = null;
        if (nav == null) return;
        var windows = _reg.Windows.Where(x => x.TopBar && x.Id != "host/Mods").ToList();
        if (windows.Count == 0) return;
        _modsDrop = MakeModsDropdown(); nav.AddChild(_modsDrop);          // every mod window is listed here
        foreach (var w in windows.Where(x => x.Pinned))                  // pinned ones also get their own button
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
