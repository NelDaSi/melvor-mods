using Godot;

namespace MelvorMods.Host;

/// <summary>Borrows the game's own UI styleboxes (taken from its Settings panel) so mod UI looks native. Falls back to plain styles if the game's nodes are not around.</summary>
internal static class GameStyle
{
    private static StyleBox? _panel, _ribbon, _closeN, _closeH, _closeP, _btnN, _btnH, _btnP;
    private static bool _loaded;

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
        var settings = FindByType(root, "SettingsPanel");
        if (settings == null) return false;
        _panel = Copy(settings.GetNodeOrNull<Control>("MarginContainer/PanelContainer"), "panel");
        _ribbon = Copy(settings.GetNodeOrNull<Control>("Control3/PanelContainer2"), "panel");
        var close = settings.GetNodeOrNull<Control>("Control2/MarginContainer/CloseButton");
        _closeN = Copy(close, "normal"); _closeH = Copy(close, "hover"); _closeP = Copy(close, "pressed");
        var b = FindByName(settings, "GameSettingsButton") as Control;
        _btnN = Copy(b, "normal"); _btnH = Copy(b, "hover"); _btnP = Copy(b, "pressed");
        return _loaded = _panel != null && _btnN != null;
    }

    private static Node? FindByName(Node n, string name) => n.FindChild(name, true, false);

    private static StyleBox Dup(StyleBox? s, StyleBox fallback) => s != null ? (StyleBox)s.Duplicate() : fallback;

    public static StyleBox Panel() { Load(); return Dup(_panel, Ui.Solid()); }

    /// <summary>The cream ribbon the game uses for window titles.</summary>
    public static Control Ribbon(string text)
    {
        Load();
        var p = new PanelContainer { CustomMinimumSize = new Vector2(150, 0), ZIndex = 1 };
        p.AddThemeStyleboxOverride("panel", Dup(_ribbon, Ui.Solid()));
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", 14);
        if (_ribbon != null) l.AddThemeColorOverride("font_color", new Color(0.1f, 0.1f, 0.1f));
        p.AddChild(l);
        return p;
    }

    public static Button CloseButton()
    {
        Load();
        var b = new Button { CustomMinimumSize = new Vector2(32, 32), FocusMode = Control.FocusModeEnum.None, Text = _closeN == null ? "X" : "" };
        Apply(b, _closeN, _closeH, _closeP);
        if (_closeN != null) b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        return b;
    }

    /// <summary>Make a button look like the game's menu buttons.</summary>
    public static Button Style(Button b)
    {
        Load();
        Apply(b, _btnN, _btnH, _btnP);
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
