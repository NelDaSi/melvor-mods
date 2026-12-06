using Godot;

namespace MelvorMods.Host;

/// <summary>The F1 "Mods" window: lists every mod window, lets the user open it and rebind its key.</summary>
internal sealed class ModsMenu
{
    private readonly WindowRegistry _reg;
    private CanvasLayer? _layer;
    private VBoxContainer? _rows;
    private bool _dirty = true;

    private readonly Action _reload;

    public ModsMenu(WindowRegistry reg, Action reload)
    {
        _reg = reg; _reload = reload;
        reg.Changed += () => _dirty = true;
    }

    public void Toggle()
    {
        Ensure();
        _layer!.Visible = !_layer.Visible;
        if (_layer.Visible) Rebuild();
    }

    /// <summary>Per-frame: refresh rows while visible if something changed.</summary>
    public void Frame()
    {
        if (_layer is { Visible: true } && _dirty) Rebuild();
    }

    private void Ensure()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) return;
        _layer = new CanvasLayer { Layer = 100, Visible = false, Name = "MelvorModsMenu" };
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Solid());
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        panel.GrowHorizontal = Control.GrowDirection.Both; panel.GrowVertical = Control.GrowDirection.Both;
        panel.CustomMinimumSize = new Vector2(480, 0);
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 14);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        var title = new Label { Text = "Mods" };
        title.AddThemeFontSizeOverride("font_size", 22);
        box.AddChild(title);
        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 6);
        box.AddChild(_rows);
        var bottom = new HBoxContainer();
        var reset = new Button { Text = "Reset all keys" };
        reset.Pressed += () => _reg.ResetAll();
        var reload = new Button { Text = "Reload mods" };
        reload.Pressed += () => { _dirty = true; _reload(); };
        var close = new Button { Text = "Close" };
        close.Pressed += Toggle;
        bottom.AddChild(reset); bottom.AddChild(reload); bottom.AddChild(close);
        box.AddChild(bottom);
        margin.AddChild(box); panel.AddChild(margin); _layer.AddChild(panel);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_layer);
    }

    private void Rebuild()
    {
        _dirty = false;
        foreach (var c in _rows!.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        if (_reg.Windows.Count == 0) _rows.AddChild(new Label { Text = "No mod windows installed." });
        foreach (var w in _reg.Windows.Where(x => x.Id != "host/Mods"))
        {
            var row = new HBoxContainer();
            var open = new Button { Text = w.Title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var win = w;
            open.Pressed += () => { Toggle(); win.Toggle(); };
            var keyBtn = new Button { Text = _reg.Capturing == w ? "press a key…" : w.KeyLabel, CustomMinimumSize = new Vector2(130, 0) };
            keyBtn.Pressed += () => _reg.BeginCapture(win);
            var off = new Button { Text = "Off" };
            off.Pressed += () => _reg.SetKey(win, default);
            row.AddChild(open); row.AddChild(keyBtn); row.AddChild(off);
            var others = _reg.Sharing(w).Select(o => o.Title).ToList();
            if (others.Count > 0)
            {
                var warn = new Label { Text = "shared with " + string.Join(", ", others) };
                warn.AddThemeColorOverride("font_color", new Color(1f, 0.6f, 0.2f));
                var col = new VBoxContainer(); col.AddChild(row); col.AddChild(warn); _rows.AddChild(col);
            }
            else _rows.AddChild(row);
        }
    }
}
