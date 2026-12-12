using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace MelvorMods.Host;

/// <summary>
/// The F1 "Mods" window, laid out like the Task Queue: ribbon, a header strip, tabs, a list on the left and an
/// info/config pane on the right. Tabs: Mods (installed mods and their windows), Hotkeys (every key at once), Log (loader.log).
/// </summary>
internal sealed class ModsMenu
{
    private static readonly Color Cream = new(0.93f, 0.89f, 0.78f);
    private static readonly Color Muted = new(0.70f, 0.67f, 0.60f);
    private static readonly Color Gold = new(0.85f, 0.64f, 0.25f);
    private static readonly Color Green = new(0.56f, 0.82f, 0.54f);
    private static readonly Color Salmon = new(0.93f, 0.60f, 0.50f);

    private readonly WindowRegistry _reg;
    private readonly SettingsStore _settings;
    private readonly Action _reload;
    private readonly Action<string> _reloadOne;
    private readonly Func<List<ModInfo>> _mods;
    private readonly Action<string, bool> _setEnabled;
    private readonly Updater _upd;
    private PanelContainer? _updCard;
    private Label? _updText, _updNotes;
    private HBoxContainer? _updBtns;
    private ScrollContainer? _updNotesBox;
    private int _updRev = -1;
    private bool _showNotes;

    private Control? _holder;
    private bool _dirty = true;
    private string? _selected;
    private int _tab;
    private readonly List<Control> _pages = new();
    private readonly List<Button> _tabs = new();
    private Label? _title, _sub;
    private VBoxContainer? _modList, _detail, _keyList;
    private RichTextLabel? _logText;
    private Label? _logInfo;
    private OptionButton? _levelPick, _tagPick;
    private CheckBox? _follow;

    // log view
    private bool _logDirty = true;
    private ulong _logCheckedAt;
    private long _logLen = -1;
    private int _level;            // 0 all, 1 warnings and errors, 2 errors
    private bool _session = true;  // only since the game started
    private string _tag = "";      // "" = every source

    public ModsMenu(WindowRegistry reg, SettingsStore settings, Action reload, Func<List<ModInfo>> mods, Action<string, bool> setEnabled, Action<string> reloadOne, Updater updater)
    {
        _upd = updater; _reg = reg; _settings = settings; _reload = reload; _mods = mods; _setEnabled = setEnabled; _reloadOne = reloadOne;
        reg.Changed += () => _dirty = true;
    }

    // ---- resizing: a handle in the bottom-right corner; the window is centred, so each pixel the corner moves is two pixels of size
    private const float MinW = 980, MinH = 560;
    private Vector2 _size = new(1160, 720);
    private static string SizePath => Path.Combine(Paths.Home, "mods-window.json");

    private void LoadSize()
    {
        try { if (File.Exists(SizePath) && System.Text.Json.JsonSerializer.Deserialize<float[]>(File.ReadAllText(SizePath)) is { Length: 2 } a) _size = new(a[0], a[1]); } catch { }
    }
    private void SaveSize() { try { File.WriteAllText(SizePath, System.Text.Json.JsonSerializer.Serialize(new[] { _size.X, _size.Y })); } catch { } }

    /// <summary>Clamp to the minimum and to the screen, then set.</summary>
    private void ApplySize(Control holder, Vector2 want)
    {
        var vp = holder.GetViewport()?.GetVisibleRect().Size ?? new Vector2(1920, 1080);
        _size = new Vector2(Math.Clamp(want.X, MinW, Math.Max(MinW, vp.X - 40)), Math.Clamp(want.Y, MinH, Math.Max(MinH, vp.Y - 40)));
        holder.CustomMinimumSize = _size; holder.Size = _size;
    }

    private Control ResizeHandle(Control holder)
    {
        var h = new Control { CustomMinimumSize = new Vector2(20, 20), MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Fdiagsize };
        GameStyle.AttachGameTooltip(h, "", "Drag to resize");
        var col = new Color(0.886f, 0.859f, 0.804f, 0.7f);
        h.Draw += () => { for (int i = 1; i <= 3; i++) h.DrawLine(new Vector2(20, 20 - i * 6), new Vector2(20 - i * 6, 20), col, 2f); };
        bool down = false;
        h.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb) { down = mb.Pressed; if (!down) SaveSize(); }
            else if (ev is InputEventMouseMotion mm && down) ApplySize(holder, _size + mm.Relative * 2f);
        };
        return h;
    }

    /// <summary>Dev control channel: set the window size (as if dragged).</summary>
    public string SetSizeCmd(float w, float h) { Ensure(); ApplySize(_holder!, new Vector2(w, h)); SaveSize(); return $"size {_size.X}x{_size.Y}"; }

    public bool IsOpen => _holder != null && GameModal.IsOpen(_holder);

    public void Toggle()
    {
        Ensure();
        if (GameModal.IsOpen(_holder!)) GameModal.Close(_holder!);
        else { _dirty = true; _logDirty = true; _updRev = -1; Rebuild(); RefreshUpdate(); GameModal.Open(_holder!, null); }
    }

    /// <summary>Dev control channel: show a tab (0 Mods, 1 Hotkeys, 2 Log).</summary>
    public string ShowTabCmd(int i, string? mod = null) { Ensure(); if (mod != null) { _selected = mod; _dirty = true; } ShowTab(i); if (!IsOpen) Toggle(); return $"tab {i}"; }

    /// <summary>Per-frame: refresh what is visible if something changed.</summary>
    public void Frame()
    {
        if (!IsOpen) return;
        if (_dirty) Rebuild();
        RefreshUpdate();
        if (_tab == 2) RefreshLog();
    }

    // ---------------------------------------------------------------- small helpers
    private static Font? GameFont(string weight) => ResourceLoader.Load<Font>($"res://Assets/Fonts/Default/Static/Default_{weight}.ttf");

    private static StyleBoxFlat Round(Color bg, Color? border = null, int r = 4)
    {
        var sb = new StyleBoxFlat { BgColor = bg, CornerRadiusTopLeft = r, CornerRadiusTopRight = r, CornerRadiusBottomLeft = r, CornerRadiusBottomRight = r };
        if (border is Color c) { sb.BorderColor = c; sb.SetBorderWidthAll(1); }
        return sb;
    }

    private static StyleBoxFlat Inset(int mx = 12, int my = 10)
    {
        var sb = Round(new Color(0.05f, 0.05f, 0.05f, 0.85f), new Color(0.30f, 0.27f, 0.20f), 6);
        sb.ContentMarginLeft = mx; sb.ContentMarginRight = mx; sb.ContentMarginTop = my; sb.ContentMarginBottom = my; return sb;
    }

    private static PanelContainer Card(Control content, bool selected = false)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var sb = Round(selected ? new Color(0.16f, 0.14f, 0.07f, 0.95f) : new Color(0.05f, 0.05f, 0.05f, 0.85f), selected ? new Color(0.93f, 0.84f, 0.6f) : new Color(0.22f, 0.22f, 0.22f), 6);
        sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 8; sb.ContentMarginBottom = 8;
        card.AddThemeStyleboxOverride("panel", sb); card.AddChild(content); return card;
    }

    private static Label Text(string text, int size = 14, Color? color = null, bool bold = false, bool wrap = false)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (wrap) { l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.CustomMinimumSize = new Vector2(120, 0); l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; }
        l.AddThemeFontSizeOverride("font_size", size);
        if (color is Color c) l.AddThemeColorOverride("font_color", c);
        if (bold && GameFont("Bold") is { } f) l.AddThemeFontOverride("font", f);
        return l;
    }

    private static Label Section(string text) => Text(text, 16, Colors.White, bold: true);

    private static Button Btn(string text, Action act, string? tip = null, int minW = 0, Color? tint = null)
    {
        var b = GameStyle.Style(new Button { Text = text, CustomMinimumSize = new Vector2(minW, 0), FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        if (tint is Color c) b.Modulate = c;
        if (tip != null) GameStyle.AttachGameTooltip(b, "", tip);
        b.Pressed += act; return b;
    }

    private static Control Spacer() => new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };

    private static Theme MakeTheme()
    {
        var t = GameStyle.ModTheme();
        var medium = GameFont("Medium");
        if (medium != null) { t.DefaultFont = medium; foreach (var ty in new[] { "Label", "Button", "OptionButton", "CheckBox", "LineEdit", "RichTextLabel" }) t.SetFont("font", ty, medium); }
        t.DefaultFontSize = 14;
        t.SetColor("font_color", "Label", Cream);
        t.SetColor("default_color", "RichTextLabel", Cream);
        foreach (var ty in new[] { "Button", "OptionButton" })
        {
            t.SetColor("font_color", ty, Cream); t.SetColor("font_hover_color", ty, Colors.White); t.SetColor("font_pressed_color", ty, Colors.White);
            t.SetColor("font_focus_color", ty, Cream); t.SetColor("font_hover_pressed_color", ty, Colors.White);
        }
        return t;
    }

    // ---------------------------------------------------------------- frame
    private void Ensure()
    {
        if (_holder != null && GodotObject.IsInstanceValid(_holder)) return;
        _pages.Clear(); _tabs.Clear();
        LoadSize();
        var holder = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(MinW, 0) };
        _holder = holder; holder.Theme = MakeTheme();
        holder.AddThemeConstantOverride("separation", -18); // the ribbon overlaps the panel's top edge
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(GameStyle.Ribbon("Mods"));
        holder.AddChild(ribbonRow);
        var back = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; back.AddThemeStyleboxOverride("panel", GameStyle.Backing());
        var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", GameStyle.Panel());
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18);
        margin.AddThemeConstantOverride("margin_top", 24);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 8);

        var head = new HBoxContainer();
        var close = GameStyle.CloseButton(); close.Pressed += Toggle;
        head.AddChild(Spacer()); head.AddChild(close); box.AddChild(head);

        // header strip: what is installed, and the one global action
        var strip = new HBoxContainer(); strip.AddThemeConstantOverride("separation", 14);
        var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; info.AddThemeConstantOverride("separation", 4);
        _title = Text("Mods", 18, Colors.White, bold: true); _sub = Text("", 13, Muted);
        info.AddChild(_title); info.AddChild(_sub); strip.AddChild(info);
        strip.AddChild(Btn("Reload all mods", () => { _dirty = true; _reload(); }, "Unload every mod and load it again from disk", 150));
        var stripCard = new PanelContainer(); stripCard.AddThemeStyleboxOverride("panel", Inset()); stripCard.AddChild(strip); box.AddChild(stripCard);
        BuildUpdateBar(box);

        // tabs
        var tabBar = new HBoxContainer(); tabBar.AddThemeConstantOverride("separation", 4);
        var group = new ButtonGroup();
        VBoxContainer Page(string title)
        {
            var page = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill }; page.AddThemeConstantOverride("separation", 8);
            var tab = GameStyle.Style(new Button { Text = title, ToggleMode = true, ButtonGroup = group, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None });
            int idx = _pages.Count; tab.Pressed += () => ShowTab(idx);
            tabBar.AddChild(tab); _tabs.Add(tab); _pages.Add(page); return page;
        }
        var modsPage = Page("Mods"); var keysPage = Page("Hotkeys"); var logPage = Page("Log");
        box.AddChild(tabBar);
        var pageHost = new MarginContainer { CustomMinimumSize = new Vector2(0, 300), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        foreach (var pg in _pages) pageHost.AddChild(pg);
        box.AddChild(pageHost);
        var sizeRow = new HBoxContainer(); sizeRow.AddChild(Spacer()); sizeRow.AddChild(ResizeHandle(holder));
        box.AddChild(sizeRow);
        ApplySize(holder, _size);

        // Mods: the list on the left, the selected mod on the right
        // listRight: the list is a narrow column on the right (listW wide) and the pane takes the rest on the left
        (VBoxContainer list, VBoxContainer pane) Split(Control page, int paneW, bool listRight = false, int listW = 0)
        {
            var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; split.AddThemeConstantOverride("separation", 12);
            var left = new ScrollContainer { SizeFlagsHorizontal = listRight ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(listRight ? listW : 0, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; list.AddThemeConstantOverride("separation", 5);
            left.AddChild(list);
            var pane = new PanelContainer { CustomMinimumSize = new Vector2(listRight ? 0 : paneW, 0), SizeFlagsHorizontal = listRight ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            pane.AddThemeStyleboxOverride("panel", Inset(14, 12));
            var ps = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            var pb = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; pb.AddThemeConstantOverride("separation", 10);
            ps.AddChild(pb); pane.AddChild(ps);
            if (listRight) { split.AddChild(pane); split.AddChild(left); } else { split.AddChild(left); split.AddChild(pane); }
            page.AddChild(split);
            return (list, pb);
        }
        (_modList, _detail) = Split(modsPage, 0, listRight: true, listW: 290);

        // Hotkeys: every window's key, plus a reset
        VBoxContainer keyHelp;
        (_keyList, keyHelp) = Split(keysPage, 300);
        keyHelp.AddChild(Section("Hotkeys"));
        keyHelp.AddChild(Text("Click a key to change it, then press the new key. Esc cancels. \"Off\" removes the key; the window still opens from the Mods button.", 13, Muted, wrap: true));
        keyHelp.AddChild(Text("Hotkeys do not fire while you are typing in a text field.", 13, Muted, wrap: true));
        keyHelp.AddChild(new HSeparator());
        keyHelp.AddChild(Btn("Reset all keys", () => _reg.ResetAll(), "Put every window back on its default key (pins stay as they are)"));

        // Log: the text on the left, what to show on the right
        BuildLogPage(logPage);

        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        ShowTab(_tab);
    }

    // ---------------------------------------------------------------- updates
    private void BuildUpdateBar(VBoxContainer box)
    {
        _updCard = new PanelContainer { Visible = false };
        var sb = Round(new Color(0.16f, 0.14f, 0.07f, 0.95f), Gold, 6); sb.ContentMarginLeft = 12; sb.ContentMarginRight = 12; sb.ContentMarginTop = 8; sb.ContentMarginBottom = 8;
        _updCard.AddThemeStyleboxOverride("panel", sb);
        var col = new VBoxContainer(); col.AddThemeConstantOverride("separation", 6);
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
        _updText = Text("", 14, Cream, wrap: true); _updText.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _updBtns = new HBoxContainer(); _updBtns.AddThemeConstantOverride("separation", 6);
        row.AddChild(_updText); row.AddChild(_updBtns); col.AddChild(row);
        _updNotes = Text("", 12, Muted, wrap: true);
        _updNotesBox = new ScrollContainer { CustomMinimumSize = new Vector2(0, 130), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Visible = false };
        _updNotesBox.AddChild(_updNotes); col.AddChild(_updNotesBox);
        _updCard.AddChild(col); box.AddChild(_updCard);
    }

    /// <summary>Redraws the update bar only when the updater's state changed.</summary>
    private void RefreshUpdate()
    {
        if (_updCard == null || !GodotObject.IsInstanceValid(_updCard) || _upd.Revision == _updRev) return;
        _updRev = _upd.Revision;
        var u = _upd;
        _updCard.Visible = u.State != Updater.Phase.Dev;
        Clear(_updBtns!);
        var attention = u.State is Updater.Phase.Available or Updater.Phase.Reinstall;
        _updText!.Text = u.State == Updater.Phase.Available ? $"{u.Message}  Updating reloads the mods in a second or two; no restart needed." : u.Message;
        _updText.AddThemeColorOverride("font_color", u.State == Updater.Phase.Error ? Salmon : attention ? new Color(0.98f, 0.88f, 0.55f) : Cream);
        if (u.State == Updater.Phase.Available) _updBtns!.AddChild(Btn("Update mods now", () => _upd.UpdateNow(), "Download this release, check it, and reload the mods", 140, Green));
        if (u.State == Updater.Phase.Reinstall) _updBtns!.AddChild(Btn("Open download page", () => OS.ShellOpen(_upd.Page), "Opens the release page in your browser", 150, Green));
        if (attention)
        {
            _updBtns!.AddChild(Btn(_showNotes ? "Hide notes" : "What's new", () => { _showNotes = !_showNotes; _updRev = -1; }, "Show what changed in this release"));
            _updBtns.AddChild(Btn("Skip this version", () => { _showNotes = false; _upd.Skip(); }, "Stop reminding me about this release"));
        }
        else if (!u.Busy) _updBtns!.AddChild(Btn("Check now", () => _upd.CheckNow(), "Ask GitHub if a newer release exists"));
        var auto = new CheckBox { Text = "Check daily", ButtonPressed = u.AutoCheck, FocusMode = Control.FocusModeEnum.None };
        GameStyle.AttachGameTooltip(auto, "", "Once a day the game asks GitHub whether a newer release exists. Nothing else is sent.");
        auto.Toggled += v => _upd.AutoCheck = v; _updBtns!.AddChild(auto);
        _updNotesBox!.Visible = attention && _showNotes;
        _updNotes!.Text = string.IsNullOrWhiteSpace(u.Notes) ? "(The release has no notes.)" : u.Notes.Replace("\r", "");
    }

    private void ShowTab(int i)
    {
        _tab = i;
        for (int k = 0; k < _pages.Count; k++) { _pages[k].Visible = k == i; _tabs[k].SetPressedNoSignal(k == i); _tabs[k].Modulate = k == i ? Colors.White : new Color(0.75f, 0.75f, 0.75f); }
        if (i == 2) { _logDirty = true; RefreshLog(); }
    }

    // ---------------------------------------------------------------- Mods and Hotkeys tabs
    private void Rebuild()
    {
        _dirty = false;
        var mods = _mods();
        if (_selected == null || mods.All(m => m.Id != _selected)) _selected = mods.FirstOrDefault()?.Id;
        int on = mods.Count(m => m.On && m.Loaded), bad = mods.Count(m => m.On && !m.Loaded), win = _reg.Windows.Count(w => w.Id != "host/Mods");
        _sub!.Text = $"{mods.Count} installed  ·  {on} running  ·  {win} window{(win == 1 ? "" : "s")}" + (bad > 0 ? $"  ·  {bad} failed to load (see the Log tab)" : "");
        _sub.AddThemeColorOverride("font_color", bad > 0 ? Salmon : Muted);

        Clear(_modList!);
        if (mods.Count == 0) _modList!.AddChild(Text("No mods installed. Put a mod folder in the mods folder and press Reload all mods.", 14, Muted, wrap: true));
        foreach (var m in mods) _modList!.AddChild(ModCard(m));
        BuildDetail(mods.FirstOrDefault(m => m.Id == _selected));

        Clear(_keyList!);
        foreach (var w in _reg.Windows.Where(x => x.Id != "host/Mods")) _keyList!.AddChild(Card(WindowRow(w, keys: true)));
        if (_reg.Windows.Count(x => x.Id != "host/Mods") == 0) _keyList!.AddChild(Text("No mod windows installed.", 14, Muted));
    }

    private static void Clear(Node n) { foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); } }

    private Control ModCard(ModInfo m)
    {
        var (word, col) = !m.On ? ("Off", Muted) : m.Loaded ? ("On", Green) : ("Failed", Salmon);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; row.AddThemeConstantOverride("separation", 12);
        var badge = new PanelContainer { CustomMinimumSize = new Vector2(40, 40), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        badge.AddThemeStyleboxOverride("panel", Round(m.On ? new Color(0.18f, 0.29f, 0.18f) : new Color(0.27f, 0.25f, 0.21f), null, 8));
        var initials = new Label { Text = Initials(m.Name), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        initials.AddThemeFontSizeOverride("font_size", 14); initials.AddThemeColorOverride("font_color", m.On ? new Color(0.79f, 0.94f, 0.77f) : Muted);
        if (GameFont("Bold") is { } bf) initials.AddThemeFontOverride("font", bf);
        badge.AddChild(initials); row.AddChild(badge);
        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore }; mid.AddThemeConstantOverride("separation", 3);
        mid.AddChild(Text(m.Name, 15, null, bold: true));
        var sub = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; sub.AddThemeConstantOverride("separation", 8);
        sub.AddChild(Text(word, 12, col, bold: true)); sub.AddChild(Text($"v{m.Version}", 12, Muted));
        mid.AddChild(sub);
        row.AddChild(mid);
        var id = m.Id;
        var card = Card(row, selected: m.Id == _selected);
        card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } && _selected != id) { _selected = id; _dirty = true; } };
        return card;
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0][0]}{parts[1][0]}" : name.Length >= 2 ? name[..2] : name;
    }

    private void BuildDetail(ModInfo? m)
    {
        var d = _detail!; Clear(d);
        if (m == null) { d.AddChild(Text("Select a mod on the left.", 14, Muted)); return; }
        var id = m.Id;
        d.AddChild(Text(m.Name, 20, Colors.White, bold: true));
        var (word, col) = !m.On ? ("Switched off", Muted) : m.Loaded ? ("Running", Green) : ("Failed to load: open the Log tab to see why", Salmon);
        d.AddChild(Text($"v{m.Version}  ·  {word}", 13, col, wrap: true));
        if (m.Description != "") d.AddChild(Text(m.Description, 14, null, wrap: true));
        var actions = new HBoxContainer(); actions.AddThemeConstantOverride("separation", 6);
        actions.AddChild(Btn(m.On ? "Switch off" : "Switch on", () => { _setEnabled(id, !m.On); _dirty = true; }, null, 0));
        if (m.On) actions.AddChild(Btn("Reload this mod", () => { _reloadOne(id); _dirty = true; }, "Unload it and load it again from disk"));
        d.AddChild(actions);

        var st = m.On && m.Loaded ? _settings.Find(id) : null;
        if (st != null && st.Defs.Count > 0)
        {
            d.AddChild(new HSeparator());
            var head = new HBoxContainer(); head.AddChild(Section("Settings")); head.AddChild(Spacer());
            head.AddChild(Btn("Reset all", () => { st.ResetAll(); _dirty = true; }, "Put every setting of this mod back to its default"));
            d.AddChild(head);
            foreach (var def in st.Defs) d.AddChild(SettingRow(st, def));
        }
        d.AddChild(new HSeparator());
        d.AddChild(Section("Windows"));
        var wins = _reg.Windows.Where(w => w.Id.StartsWith(id + "/")).ToList();
        if (wins.Count == 0) d.AddChild(Text(m.On ? "This mod has no window." : "Switch the mod on to see its windows.", 13, Muted));
        foreach (var w in wins) d.AddChild(Card(WindowRow(w, keys: false)));

        if (m.Dependencies.Count > 0) { d.AddChild(new HSeparator()); d.AddChild(Section("Needs")); d.AddChild(Text(string.Join(", ", m.Dependencies), 13, Muted, wrap: true)); }
        d.AddChild(new HSeparator());
        d.AddChild(Text(m.Dir, 11, Muted, wrap: true));
        d.AddChild(Btn("Open its folder", () => OS.ShellOpen(m.Dir), "Show the mod's files in Finder"));
    }

    /// <summary>One window. On the Mods tab: its title, Open and the key it uses. On the Hotkeys tab: its key, No key and Pin.</summary>
    private Control WindowRow(ModWindow w, bool keys)
    {
        var col = new VBoxContainer(); col.AddThemeConstantOverride("separation", 6);
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 6);
        if (!keys)
        {
            row.AddChild(Text(w.Title, 15, null, bold: true)); row.AddChild(Spacer());
            row.AddChild(Text(w.Chord.IsNone ? "no key" : w.KeyLabel, 12, Muted));
            row.AddChild(Btn("Open", () => { Toggle(); w.Toggle(); }, "Open this window. Change its key in the Hotkeys tab."));
            col.AddChild(row); return col;
        }
        col.AddChild(Text(w.Title, 15, null, bold: true));
        var cap = _reg.Capturing == w;
        row.AddChild(Btn(cap ? "press a key…" : w.KeyLabel, () => _reg.BeginCapture(w), "Click, then press the key you want", 96, cap ? new Color(1f, 0.85f, 0.5f) : null));
        row.AddChild(Btn("No key", () => _reg.SetKey(w, default), "Remove the hotkey"));
        row.AddChild(Spacer());
        if (w.TopBar) row.AddChild(Btn(w.Pinned ? "Pinned" : "Pin", () => _reg.SetPinned(w, !w.Pinned), w.Pinned ? "Has its own button in the top bar. Click to unpin it. It still opens from the Mods window." : "Click to give it its own button in the top bar.", 76, w.Pinned ? new Color(0.7f, 1f, 0.7f) : null));
        col.AddChild(row);
        var others = _reg.Sharing(w).Select(o => o.Title).ToList();
        if (others.Count > 0) col.AddChild(Text("Same key as " + string.Join(", ", others), 12, Gold, wrap: true));
        return col;
    }

    /// <summary>One option: title and description, then the control (ON/OFF, or slider and number) and Reset. A gold edge marks a value that is not the default.</summary>
    private Control SettingRow(ModSettings st, SettingDef d)
    {
        var col = new VBoxContainer(); col.AddThemeConstantOverride("separation", 6);
        var title = Text(d.Title, 15, null, bold: true);
        col.AddChild(title);
        if (d.Description != "") col.AddChild(Text(d.Description, 12, Muted, wrap: true));
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
        var card = Card(col);
        Button? reset = null; Button? sw = null; HSlider? slider = null; SpinBox? spin = null; OptionButton? pick = null; Label? hint = null;
        void Refresh()
        {
            bool def = st.IsDefault(d);
            var sb = Round(def ? new Color(0.05f, 0.05f, 0.05f, 0.85f) : new Color(0.10f, 0.09f, 0.05f, 0.95f), def ? new Color(0.22f, 0.22f, 0.22f) : new Color(0.55f, 0.43f, 0.18f), 6);
            sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 8; sb.ContentMarginBottom = 8;
            if (!def) sb.BorderWidthLeft = 3;
            card.AddThemeStyleboxOverride("panel", sb);
            title.AddThemeColorOverride("font_color", def ? Cream : Gold);
            if (reset != null) reset.Disabled = def;
            if (sw != null) { bool on = st.GetBool(d.Key); sw.Text = on ? "ON" : "OFF"; sw.SetPressedNoSignal(on); sw.Modulate = on ? new Color(0.7f, 1f, 0.7f) : new Color(0.75f, 0.75f, 0.75f); }
            if (slider != null) slider.SetValueNoSignal(st.Get(d.Key));
            if (spin != null) spin.SetValueNoSignal(st.Get(d.Key));
            if (pick != null) { int i = st.GetChoice(d.Key); pick.Select(i); if (hint != null) hint.Text = d.Hints != null && i >= 0 && i < d.Hints.Length ? d.Hints[i] : ""; }
        }
        if (d.IsToggle)
        {
            sw = GameStyle.Style(new Button { ToggleMode = true, CustomMinimumSize = new Vector2(90, 0), FocusMode = Control.FocusModeEnum.None });
            sw.Toggled += on => { st.Set(d, on ? 1 : 0); Refresh(); };
            row.AddChild(sw); row.AddChild(Spacer());
        }
        else if (d.Options != null)
        {
            pick = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34), FocusMode = Control.FocusModeEnum.None };
            GameStyle.Style(pick);
            foreach (var o in d.Options) pick.AddItem(o);
            pick.ItemSelected += i => { st.Set(d, i); Refresh(); };
            row.AddChild(pick);
            if (d.Hints != null) hint = Text("", 12, Muted, wrap: true);
        }
        else
        {
            slider = new HSlider { MinValue = d.Min, MaxValue = d.Max, Step = d.Step, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
            StyleBoxFlat Track(Color c) { var t = Round(c, null, 3); t.ContentMarginTop = 3; t.ContentMarginBottom = 3; return t; }
            slider.CustomMinimumSize = new Vector2(80, 22);
            slider.AddThemeStyleboxOverride("slider", Track(new Color(0.23f, 0.20f, 0.16f)));
            slider.AddThemeStyleboxOverride("grabber_area", Track(Gold)); slider.AddThemeStyleboxOverride("grabber_area_highlight", Track(Gold));
            spin = new SpinBox { MinValue = d.Min, MaxValue = d.Max, Step = d.Step, Suffix = d.Suffix.Trim(), CustomMinimumSize = new Vector2(96, 0), UpdateOnTextChanged = true };
            slider.ValueChanged += v => { st.Set(d, v); Refresh(); };
            spin.ValueChanged += v => { st.Set(d, v); Refresh(); };
            row.AddChild(slider); row.AddChild(spin);
        }
        reset = Btn("Reset", () => { st.Reset(d); Refresh(); }, "Back to the default");
        row.AddChild(reset);
        col.AddChild(row);
        if (hint != null) col.AddChild(hint);
        Refresh();
        return card;
    }

    // ---------------------------------------------------------------- Log tab
    private void BuildLogPage(VBoxContainer page)
    {
        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; split.AddThemeConstantOverride("separation", 12);
        var textPane = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        textPane.AddThemeStyleboxOverride("panel", Inset(12, 8));
        _logText = new RichTextLabel { BbcodeEnabled = true, ScrollActive = true, ScrollFollowing = true, SelectionEnabled = true, FitContent = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _logText.AddThemeFontSizeOverride("normal_font_size", 12);
        textPane.AddChild(_logText); split.AddChild(textPane);

        var pane = new PanelContainer { CustomMinimumSize = new Vector2(300, 0), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        pane.AddThemeStyleboxOverride("panel", Inset(14, 12));
        var pb = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; pb.AddThemeConstantOverride("separation", 10);
        pb.AddChild(Section("Show"));
        _levelPick = new OptionButton { FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; GameStyle.Style(_levelPick);
        _levelPick.AddItem("Everything"); _levelPick.AddItem("Warnings and errors"); _levelPick.AddItem("Errors only");
        _levelPick.ItemSelected += i => { _level = (int)i; _logDirty = true; };
        pb.AddChild(Text("Level", 12, Muted)); pb.AddChild(_levelPick);
        _tagPick = new OptionButton { FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; GameStyle.Style(_tagPick);
        _tagPick.AddItem("All sources");
        _tagPick.ItemSelected += i => { _tag = i == 0 ? "" : _tagPick.GetItemText((int)i); _logDirty = true; };
        pb.AddChild(Text("Source", 12, Muted)); pb.AddChild(_tagPick);
        _follow = new CheckBox { Text = "Keep scrolled to the newest", ButtonPressed = true, FocusMode = Control.FocusModeEnum.None };
        _follow.Toggled += on => { if (_logText != null) { _logText.ScrollFollowing = on; if (on) _logText.ScrollToLine(Math.Max(0, _logText.GetLineCount() - 1)); } };
        pb.AddChild(_follow);
        var sess = new CheckBox { Text = "This game session only", ButtonPressed = true, FocusMode = Control.FocusModeEnum.None };
        sess.Toggled += on => { _session = on; _logDirty = true; };
        pb.AddChild(sess);
        pb.AddChild(new HSeparator());
        _logInfo = Text("", 12, Muted, wrap: true); pb.AddChild(_logInfo);
        var path = Path.Combine(Paths.Home, "loader.log");
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 6);
        row.AddChild(Btn("Copy", () => { if (_logText != null) DisplayServer.ClipboardSet(_logText.GetParsedText()); }, "Copy what is shown to the clipboard"));
        row.AddChild(Btn("Open the file", () => OS.ShellOpen(path), "Open loader.log in your text editor"));
        pb.AddChild(row);
        pane.AddChild(pb); split.AddChild(pane); page.AddChild(split);
    }

    private static readonly Regex Line = new(@"^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)\S* \[(\w+)\] \[([^\]]*)\] (.*)$", RegexOptions.Compiled);
    private sealed class Entry { public string Time = "", Level = "", Tag = "", Text = ""; }

    private void RefreshLog()
    {
        if (_logText == null) return;
        var now = Time.GetTicksMsec();
        if (!_logDirty && now - _logCheckedAt < 1000) return;
        _logCheckedAt = now;
        var path = Path.Combine(Paths.Home, "loader.log");
        long len = File.Exists(path) ? new FileInfo(path).Length : 0;
        if (!_logDirty && len == _logLen) return;
        _logDirty = false; _logLen = len;

        var entries = new List<Entry>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            const int Tail = 400_000;
            if (fs.Length > Tail) fs.Seek(-Tail, SeekOrigin.End);
            using var sr = new StreamReader(fs);
            string? ln; Entry? cur = null;
            while ((ln = sr.ReadLine()) != null)
            {
                var m = Line.Match(ln);
                if (m.Success) entries.Add(cur = new Entry { Time = m.Groups[1].Value[11..], Level = m.Groups[2].Value, Tag = m.Groups[3].Value, Text = m.Groups[4].Value });
                else if (cur != null) cur.Text += "\n" + ln;
            }
        }
        catch (Exception ex) { _logText.Text = "Could not read the log: " + ex.Message; return; }

        if (_session) { int start = entries.FindLastIndex(e => e.Text.StartsWith("First frame on thread")); if (start > 0) entries.RemoveRange(0, start); }
        var tags = entries.Select(e => e.Tag).Distinct().OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
        if (_tagPick != null && _tagPick.ItemCount != tags.Count + 1)
        {
            _tagPick.Clear(); _tagPick.AddItem("All sources"); foreach (var t in tags) _tagPick.AddItem(t);
            int at = _tag == "" ? 0 : tags.IndexOf(_tag) + 1; _tagPick.Select(Math.Max(0, at));
        }
        int Rank(string l) => l == "ERROR" ? 2 : l == "WARN" ? 1 : 0;
        var shown = entries.Where(e => Rank(e.Level) >= _level && (_tag == "" || e.Tag == _tag)).ToList();
        const int Max = 600;
        var skip = Math.Max(0, shown.Count - Max);
        var sb = new StringBuilder();
        foreach (var e in shown.Skip(skip))
        {
            var col = e.Level == "ERROR" ? Salmon : e.Level == "WARN" ? Gold : Cream;
            sb.Append($"[color={Muted.ToHtml(false)}]{e.Time}[/color]  [color={Gold.ToHtml(false)}]{Esc(e.Tag)}[/color]  [color={col.ToHtml(false)}]{(e.Level == "INFO" ? "" : e.Level + "  ")}{Esc(e.Text)}[/color]\n");
        }
        _logText.Text = ""; _logText.AppendText(sb.Length == 0 ? $"[color={Muted.ToHtml(false)}]Nothing to show with these filters.[/color]" : sb.ToString().TrimEnd('\n'));
        if (_follow?.ButtonPressed == true) _logText.ScrollToLine(Math.Max(0, _logText.GetLineCount() - 1));
        int errs = entries.Count(e => e.Level == "ERROR"), warns = entries.Count(e => e.Level == "WARN");
        _logInfo!.Text = $"{shown.Count} line{(shown.Count == 1 ? "" : "s")} shown" + (skip > 0 ? $" (the newest {Max})" : "") + $"\n{errs} error{(errs == 1 ? "" : "s")}, {warns} warning{(warns == 1 ? "" : "s")} in {(_session ? "this session" : "the recent log")}.";
    }

    private static string Esc(string s) => s.Replace("[", "[lb]").Replace("]", "[rb]");
}
