using Godot;

namespace MelvorMods.Host;

/// <summary>Borrows the game's own UI styleboxes (taken from its Settings panel) so mod UI looks native. Falls back to plain styles if the game's nodes are not around.</summary>
internal static class GameStyle
{
    private static StyleBox? _navH, _navP, _tip;
    private static StyleBox? _panel, _ribbon, _closeN, _closeH, _closeP, _btnN, _btnH, _btnP;
    private static bool _loaded;
    private static LabelSettings? _ribbonText, _closeText;

    private static Label? FirstLabel(Node n)
    {
        if (n is Label l) return l;
        foreach (var c in n.GetChildren()) { var r = FirstLabel(c); if (r != null) return r; }
        return null;
    }

    private static Node? FindByType(Node n, string typeName)
    {
        if (n.GetType().Name == typeName) return n;
        foreach (var c in n.GetChildren()) { var r = FindByType(c, typeName); if (r != null) return r; }
        return null;
    }

    private static StyleBox? Copy(Control? c, string name) => c != null && c.HasThemeStylebox(name) ? (StyleBox)c.GetThemeStylebox(name).Duplicate() : null;

    /// <summary>True once the game's styles have been captured.</summary>
    public static bool Load()
    {
        if (_loaded) return true;
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var nav = FindByType(root, "SimpleNavigationButton") as Control;
        if (nav != null) { _navH = Copy(nav, "hover"); _navP = Copy(nav, "pressed"); _tip = Copy(nav.GetNodeOrNull<Control>("Tooltip/TextPanel"), "panel"); }
        var settings = FindByType(root, "SettingsPanel");
        if (settings == null) return false;
        _panel = Copy(settings.GetNodeOrNull<Control>("MarginContainer/PanelContainer"), "panel");
        _ribbon = Copy(settings.GetNodeOrNull<Control>("MarginContainer/Control3/PanelContainer2"), "panel");
        var rl = settings.GetNodeOrNull<Control>("MarginContainer/Control3/PanelContainer2") is Control rp ? FirstLabel(rp) : null;
        if (rl?.LabelSettings != null) _ribbonText = (LabelSettings)rl.LabelSettings.Duplicate();
        var close = settings.GetNodeOrNull<Control>("MarginContainer/Control2/MarginContainer/CloseButton");
        var cl = close != null ? FirstLabel(close) : null;
        if (cl?.LabelSettings != null) _closeText = (LabelSettings)cl.LabelSettings.Duplicate();
        _closeN = Copy(close, "normal"); _closeH = Copy(close, "hover"); _closeP = Copy(close, "pressed");
        var b = FindByName(settings, "GameSettingsButton") as Control;
        _btnN = Copy(b, "normal"); _btnH = Copy(b, "hover"); _btnP = Copy(b, "pressed");
        return _loaded = _panel != null && _btnN != null;
    }

    private static Node? FindByName(Node n, string name) => n.FindChild(name, true, false);

    private static StyleBox Dup(StyleBox? s, StyleBox fallback) => s != null ? (StyleBox)s.Duplicate() : fallback;

    /// <summary>Hover/pressed look of the header navigation buttons (the normal state is frameless).</summary>
    public static void NavButton(Button b)
    {
        Load();
        b.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var h = Dup(_navH, new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.08f) });
        b.AddThemeStyleboxOverride("hover", h);
        b.AddThemeStyleboxOverride("pressed", Dup(_navP, h));
    }

    public static StyleBox Tooltip() { Load(); return Dup(_tip, Ui.Solid()); }

    /// <summary>Opaque dark base for the (semi-transparent) game panel texture, for windows that are not shown over a dimmed backdrop.</summary>
    public static StyleBox Backing() => new StyleBoxFlat { BgColor = new Color(0.10f, 0.10f, 0.10f, 1f) };

    public static StyleBox Panel() { Load(); return Dup(_panel, Ui.Solid()); }

    /// <summary>The cream ribbon the game uses for window titles.</summary>
    public static Control Ribbon(string text)
    {
        Load();
        var p = new PanelContainer { CustomMinimumSize = new Vector2(150, 0), ZIndex = 1 };
        p.AddThemeStyleboxOverride("panel", Dup(_ribbon, Ui.Solid()));
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        if (_ribbonText != null) l.LabelSettings = (LabelSettings)_ribbonText.Duplicate();
        else
        {
            l.AddThemeFontSizeOverride("font_size", 14);
            if (ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Bold.ttf") is Font bold) l.AddThemeFontOverride("font", bold);
            if (_ribbon != null) l.AddThemeColorOverride("font_color", new Color(0.1f, 0.1f, 0.1f));
        }
        p.AddChild(l);
        return p;
    }

    public static Button CloseButton()
    {
        Load();
        var b = new Button { CustomMinimumSize = new Vector2(32, 32), FocusMode = Control.FocusModeEnum.None, Text = "X" };
        Apply(b, _closeN, _closeH, _closeP);
        b.AddThemeFontSizeOverride("font_size", _closeText?.FontSize ?? 18);
        if (_closeText?.Font != null) b.AddThemeFontOverride("font", _closeText.Font);
        else if (ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Bold.ttf") is Font bold) b.AddThemeFontOverride("font", bold);
        if (_closeN != null) b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        return b;
    }

    /// <summary>
    /// Give a popup list (a MenuButton's or OptionButton's menu) the game's look: the dark tooltip panel, the header buttons' hover
    /// highlight and the game's font. Without this Godot draws its default grey menu.
    /// </summary>
    public static void PopupStyle(PopupMenu p)
    {
        Load();
        var panel = Dup(_tip, new StyleBoxFlat { BgColor = new Color(0.10f, 0.10f, 0.10f, 0.97f), BorderColor = new Color(0.30f, 0.27f, 0.20f), BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1 });
        foreach (var side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom }) if (panel.GetContentMargin(side) < 6) panel.SetContentMargin(side, 6);
        p.AddThemeStyleboxOverride("panel", panel);
        var hover = Dup(_navH, new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.10f) });
        p.AddThemeStyleboxOverride("hover", hover);
        p.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        p.AddThemeStyleboxOverride("separator", new StyleBoxFlat { BgColor = new Color(0.30f, 0.27f, 0.20f), ContentMarginTop = 1, ContentMarginBottom = 1 });
        var cream = new Color(0.93f, 0.89f, 0.78f);
        p.AddThemeColorOverride("font_color", cream);
        p.AddThemeColorOverride("font_hover_color", Colors.White);
        p.AddThemeColorOverride("font_disabled_color", new Color(0.55f, 0.53f, 0.48f));
        p.AddThemeFontSizeOverride("font_size", 15);
        p.AddThemeConstantOverride("v_separation", 8);
        p.AddThemeConstantOverride("item_start_padding", 8);
        p.AddThemeConstantOverride("item_end_padding", 8);
        if (ResourceLoader.Exists("res://Assets/Fonts/Default/Static/Default_Regular.ttf") && ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Regular.ttf") is Font f) p.AddThemeFontOverride("font", f);
    }

    /// <summary>Make a button look like the game's menu buttons (and style its drop-down list when it has one).</summary>
    public static Button Style(Button b)
    {
        Load();
        Apply(b, _btnN, _btnH, _btnP);
        if (b is MenuButton mb) PopupStyle(mb.GetPopup()); else if (b is OptionButton ob) PopupStyle(ob.GetPopup());
        b.FocusMode = Control.FocusModeEnum.None;
        b.AddThemeFontSizeOverride("font_size", 14);
        return b;
    }

    private static void Apply(Button b, StyleBox? n, StyleBox? h, StyleBox? p)
    {
        if (n == null) return;
        b.AddThemeStyleboxOverride("normal", (StyleBox)n.Duplicate());
        b.AddThemeStyleboxOverride("hover", (StyleBox)(h ?? n).Duplicate());
        b.AddThemeStyleboxOverride("pressed", (StyleBox)(p ?? n).Duplicate());
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }
}

internal sealed class GameStyleApi : IGameStyle
{
    public StyleBox Panel() => GameStyle.Panel();
    public StyleBox Backing() => GameStyle.Backing();
    public Control Ribbon(string text) => GameStyle.Ribbon(text);
    public Button CloseButton() => GameStyle.CloseButton();
    public void OpenModal(Control content, Action? closed = null) => GameModal.Open(content, closed);
    public void CloseModal(Control content) => GameModal.Close(content);
    public bool IsModalOpen(Control content) => GameModal.IsOpen(content);
    public T Button<T>(T button) where T : Button { GameStyle.Style(button); return button; }
}
