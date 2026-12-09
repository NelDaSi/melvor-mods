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
        Load(); ThemeTooltips();
        b.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var h = Dup(_navH, new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.08f) });
        b.AddThemeStyleboxOverride("hover", h);
        var pr = Dup(_navP, h);
        b.AddThemeStyleboxOverride("pressed", pr);
        b.AddThemeStyleboxOverride("hover_pressed", (StyleBox)pr.Duplicate());
        b.AddThemeStyleboxOverride("disabled", new StyleBoxEmpty());
    }


    private static Theme? _modTheme;
    private static bool _tipsDone;
    private static readonly Color Cream = new(0.93f, 0.89f, 0.78f);
    private static readonly Color Edge = new(0.30f, 0.27f, 0.20f);

    private static StyleBoxFlat Field(Color border) => new()
    {
        BgColor = new Color(0.07f, 0.07f, 0.07f, 1f), BorderColor = border,
        BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 5, ContentMarginBottom = 5,
    };

    private static ImageTexture BoxIcon(bool on, bool hover)
    {
        const int n = 22;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        var edge = hover ? Cream : new Color(0.55f, 0.50f, 0.38f);
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            bool border = x < 2 || y < 2 || x >= n - 2 || y >= n - 2;
            img.SetPixel(x, y, border ? edge : new Color(0.07f, 0.07f, 0.07f));
            if (on && !border && x >= 5 && y >= 5 && x < n - 5 && y < n - 5) img.SetPixel(x, y, new Color(0.35f, 0.80f, 0.35f));
        }
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>One theme for everything inside a mod window: check boxes, text fields and number fields in the game's dark/cream look.</summary>
    public static Theme ModTheme()
    {
        if (_modTheme != null) return _modTheme;
        Load();
        var t = new Theme();
        var font = ResourceLoader.Exists("res://Assets/Fonts/Default/Static/Default_Regular.ttf") ? ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Regular.ttf") : null;
        foreach (var type in new[] { "LineEdit", "SpinBox" })
        {
            if (type == "LineEdit")
            {
                t.SetStylebox("normal", type, Field(Edge)); t.SetStylebox("focus", type, Field(Cream)); t.SetStylebox("read_only", type, Field(Edge));
                t.SetColor("font_color", type, Cream); t.SetColor("caret_color", type, Cream); t.SetColor("selection_color", type, new Color(0.35f, 0.55f, 0.35f, 0.6f));
                t.SetColor("font_placeholder_color", type, new Color(0.55f, 0.53f, 0.48f)); t.SetColor("font_uneditable_color", type, new Color(0.6f, 0.58f, 0.52f));
                t.SetFontSize("font_size", type, 14); if (font != null) t.SetFont("font", type, font);
            }
        }
        t.SetColor("font_color", "SpinBox", Cream);
        foreach (var type in new[] { "CheckBox" })
        {
            t.SetIcon("unchecked", type, BoxIcon(false, false)); t.SetIcon("checked", type, BoxIcon(true, false));
            t.SetIcon("unchecked_disabled", type, BoxIcon(false, false)); t.SetIcon("checked_disabled", type, BoxIcon(true, false));
            foreach (var st in new[] { "normal", "pressed", "hover", "hover_pressed", "focus", "disabled" }) t.SetStylebox(st, type, new StyleBoxEmpty());
            foreach (var c in new[] { "font_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" }) t.SetColor(c, type, Cream);
            t.SetColor("font_hover_color", type, Colors.White);
            t.SetConstant("h_separation", type, 8); t.SetFontSize("font_size", type, 14); if (font != null) t.SetFont("font", type, font);
        }
        return _modTheme = t;
    }

    /// <summary>Godot's plain grey tooltip becomes the game's dark tooltip panel with cream text (all tooltips, including the ones outside mod windows).</summary>
    public static void ThemeTooltips()
    {
        if (_tipsDone || !Load()) return;
        var panel = (StyleBox)Tooltip().Duplicate();
        foreach (var side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom }) if (panel.GetContentMargin(side) < 8) panel.SetContentMargin(side, 8);
        foreach (var theme in new[] { ThemeDB.GetDefaultTheme(), ((SceneTree)Engine.GetMainLoop()).Root.Theme })
        {
            if (theme == null) continue;
            theme.SetStylebox("panel", "TooltipPanel", panel);
            theme.SetColor("font_color", "TooltipLabel", Cream);
            theme.SetFontSize("font_size", "TooltipLabel", 14);
        }
        _tipsDone = true;
    }

    /// <summary>
    /// A tooltip made by the game's own TextTooltip scene (torn-edge panel, pointer arrow, bold title), attached to <paramref name="host"/> so it shows on hover
    /// exactly like the header buttons' tooltips. False when the scene is not available (the caller keeps its own tooltip).
    /// </summary>
    public static bool AttachGameTooltip(Control host, string title, string text)
    {
        if (host.HasMeta("mm_tip") && host.GetMeta("mm_tip").AsGodotObject() is Node old && GodotObject.IsInstanceValid(old)) { host.RemoveChild(old); old.QueueFree(); }
        try
        {
            if (!ResourceLoader.Exists("res://Tooltips/text_tooltip.tscn")) return false;
            var tip = ResourceLoader.Load<PackedScene>("res://Tooltips/text_tooltip.tscn").Instantiate();
            tip.Name = "Tooltip";
            var t = tip.GetType();
            foreach (var (name, val) in new[] { ("DefaultTitle", title), ("DefaultText", text), ("Title", title), ("Text", text) })
                if (t.GetProperty(name) is { PropertyType: var pt } pi && pt == typeof(string) && pi.CanWrite) pi.SetValue(tip, val);
            host.AddChild(tip); host.SetMeta("mm_tip", tip);
            // the game's own buttons show it by making it visible while the mouse is over them
            if (tip is CanvasItem ci)
            {
                if (!host.HasMeta("mm_tip_wired"))
                {
                    host.SetMeta("mm_tip_wired", true);
                    host.MouseEntered += () => { if (host.HasMeta("mm_tip") && host.GetMeta("mm_tip").AsGodotObject() is CanvasItem c && GodotObject.IsInstanceValid(c)) c.Visible = true; };
                    host.MouseExited += () => { if (host.HasMeta("mm_tip") && host.GetMeta("mm_tip").AsGodotObject() is CanvasItem c && GodotObject.IsInstanceValid(c)) c.Visible = false; };
                }
            }
            // the scene may only read the text on _Ready: also push it through the game's own setters
            if (t.GetMethod("SetTitle", new[] { typeof(string) }) is { } st) st.Invoke(tip, new object[] { title });
            if (t.GetMethod("SetContent", new[] { typeof(string) }) is { } sc) sc.Invoke(tip, new object[] { text });
            return true;
        }
        catch { return false; }
    }

    /// <summary>Swap every plain tooltip (TooltipText) under <paramref name="root"/> for the game's tooltip. Cheap enough to run every few frames; texts that change later are picked up.</summary>
    public static void SweepTooltips(Node root)
    {
        if (root is Control c && c.TooltipText != "" && c.MouseFilter != Control.MouseFilterEnum.Ignore)
        {
            var text = c.TooltipText;
            if (AttachGameTooltip(c, "", text)) c.TooltipText = "";
        }
        foreach (var ch in root.GetChildren()) { if (ch.Name == "Tooltip" && ch.SceneFilePath != "") continue; SweepTooltips(ch); }
    }

    public static StyleBox Tooltip()
    {
        Load();
        if (_tip == null && ((SceneTree)Engine.GetMainLoop()).Root is { } r && FindByType(r, "SimpleNavigationButton") is Control nb)
            _tip = Copy(nb.GetNodeOrNull<Control>("Tooltip/TextPanel"), "panel");
        return Dup(_tip, new StyleBoxFlat { BgColor = new Color(20 / 255f, 19 / 255f, 18 / 255f, 0.96f), ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 10 });
    }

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
        Load(); ThemeTooltips();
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
        b.AddThemeStyleboxOverride("hover_pressed", (StyleBox)(p ?? h ?? n).Duplicate());
        b.AddThemeStyleboxOverride("disabled", (StyleBox)n.Duplicate());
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
    public void Tooltip(Control control, string text) { if (!GameStyle.AttachGameTooltip(control, "", text)) control.TooltipText = text; }
}
