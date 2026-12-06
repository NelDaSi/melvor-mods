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
        if (game && nav == null) return; // game is open but the header is not built yet
        if (game) SyncMenu();
        if (!_dirty && (nav == null || _inBar.Values.All(b => GodotObject.IsInstanceValid(b) && b.IsInsideTree()))) return;
        _dirty = false;
        SyncFloating(!game);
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
        b.AddThemeFontSizeOverride("font_size", 15);
        foreach (var s in new[] { "normal", "hover", "pressed" })
        {
            var sb = new StyleBoxFlat { BgColor = s == "normal" ? new Color(0.13f, 0.15f, 0.20f) : s == "hover" ? new Color(0.22f, 0.26f, 0.36f) : new Color(0.08f, 0.09f, 0.12f),
                BorderColor = new Color(0.38f, 0.40f, 0.50f), ContentMarginLeft = 12, ContentMarginRight = 12 };
            sb.SetBorderWidthAll(1); sb.SetCornerRadiusAll(4);
            b.AddThemeStyleboxOverride(s, sb);
        }
        var win = w;
        b.Pressed += () => win.Toggle();
        return b;
    }

    private void SyncBar(Node? nav)
    {
        foreach (var b in _inBar.Values) if (GodotObject.IsInstanceValid(b)) { b.GetParent()?.RemoveChild(b); b.QueueFree(); }
        _inBar.Clear();
        if (nav == null) return;
        foreach (var w in _reg.Windows.Where(x => x.TopBar && x.Id != "host/Mods"))
        { var b = Make(w, 52); nav.AddChild(b); _inBar[w] = b; }
    }

    private void SyncFloating(bool show)
    {
        if (_floatLayer == null || !GodotObject.IsInstanceValid(_floatLayer))
        {
            _floatLayer = new CanvasLayer { Layer = 90, Name = "MelvorModsTopBar" };
            _floatRow = new HBoxContainer();
            _floatRow.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
            _floatRow.GrowHorizontal = Control.GrowDirection.Begin;
            _floatRow.OffsetTop = 10; _floatRow.OffsetRight = -14;
            _floatRow.AddThemeConstantOverride("separation", 6);
            _floatLayer.AddChild(_floatRow);
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_floatLayer);
        }
        _floatLayer.Visible = show;
        foreach (var c in _floatRow!.GetChildren()) { _floatRow.RemoveChild(c); c.QueueFree(); }
        // before a character is open only the loader's own menu makes sense
        foreach (var w in _reg.Windows.Where(x => x.Id == "host/Mods")) _floatRow.AddChild(Make(w, 36));
    }
}
