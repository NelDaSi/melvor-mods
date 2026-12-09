using Godot;

namespace MelvorMods.Host;

/// <summary>The F1 "Mods" window: lists every mod window, lets the user open it and rebind its key.</summary>
internal sealed class ModsMenu
{
    private readonly WindowRegistry _reg;
    private Control? _holder;
    private VBoxContainer? _rows;
    private bool _dirty = true;

    private readonly Action _reload;
    private readonly Func<List<(string Id, string Name, bool On)>> _mods;
    private readonly Action<string, bool> _setEnabled;

    public ModsMenu(WindowRegistry reg, Action reload, Func<List<(string Id, string Name, bool On)>> mods, Action<string, bool> setEnabled)
    {
        _reg = reg; _reload = reload; _mods = mods; _setEnabled = setEnabled;
        reg.Changed += () => _dirty = true;
    }

    public void Toggle()
    {
        Ensure();
        if (GameModal.IsOpen(_holder!)) GameModal.Close(_holder!);
        else { Rebuild(); GameModal.Open(_holder!, null); }
    }

    /// <summary>Per-frame: refresh rows while visible if something changed.</summary>
    public void Frame()
    {
        if (_holder != null && GameModal.IsOpen(_holder) && _dirty) Rebuild();
    }

    private void Ensure()
    {
        if (_holder != null && GodotObject.IsInstanceValid(_holder)) return;
        var holder = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(560, 0) };
        _holder = holder;
        holder.AddThemeConstantOverride("separation", -18); // the ribbon overlaps the panel's top edge
        var ribbonRow = new CenterContainer(); ribbonRow.AddChild(GameStyle.Ribbon("Mods"));
        holder.AddChild(ribbonRow);
        var back = new PanelContainer();
        back.AddThemeStyleboxOverride("panel", GameStyle.Backing());
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", GameStyle.Panel());
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18);
        margin.AddThemeConstantOverride("margin_top", 26);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 8);
        _rows = new VBoxContainer(); _rows.AddThemeConstantOverride("separation", 6);
        box.AddChild(_rows);
        var bottom = new HBoxContainer(); bottom.AddThemeConstantOverride("separation", 8);
        var reset = GameStyle.Style(new Button { Text = "Reset all keys", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        reset.Pressed += () => _reg.ResetAll();
        var reload = GameStyle.Style(new Button { Text = "Reload mods", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        reload.Pressed += () => { _dirty = true; _reload(); };
        bottom.AddChild(reset); bottom.AddChild(reload);
        box.AddChild(bottom);
        var close = GameStyle.CloseButton(); close.Pressed += Toggle;
        var closeRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        closeRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); closeRow.AddChild(close);
        box.AddChild(closeRow); box.MoveChild(closeRow, 0);
        margin.AddChild(box); panel.AddChild(margin);
        back.AddChild(panel); holder.AddChild(back);
    }

    private void Rebuild()
    {
        _dirty = false;
        foreach (var c in _rows!.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        _rows.AddChild(new Label { Text = "Installed mods" });
        foreach (var m in _mods())
        {
            var mrow = new HBoxContainer(); var mm = m;
            mrow.AddChild(new Label { Text = m.Name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var sw = GameStyle.Style(new Button { Text = m.On ? "On" : "Off", CustomMinimumSize = new Vector2(70, 0) });
            sw.Pressed += () => { _setEnabled(mm.Id, !mm.On); _dirty = true; };
            mrow.AddChild(sw); _rows.AddChild(mrow);
        }
        _rows.AddChild(new HSeparator());
        _rows.AddChild(new Label { Text = "Windows" });
        if (_reg.Windows.Count == 0) _rows.AddChild(new Label { Text = "No mod windows installed." });
        foreach (var w in _reg.Windows.Where(x => x.Id != "host/Mods"))
        {
            var row = new HBoxContainer();
            var open = GameStyle.Style(new Button { Text = w.Title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var win = w;
            open.Pressed += () => { Toggle(); win.Toggle(); };
            var keyBtn = GameStyle.Style(new Button { Text = _reg.Capturing == w ? "press a key…" : w.KeyLabel, CustomMinimumSize = new Vector2(130, 0) });
            keyBtn.Pressed += () => _reg.BeginCapture(win);
            var off = GameStyle.Style(new Button { Text = "Off" });
            off.Pressed += () => _reg.SetKey(win, default);
            row.AddChild(open); row.AddChild(keyBtn); row.AddChild(off);
            if (w.TopBar)
            {
                var pin = GameStyle.Style(new Button { Text = w.Pinned ? "Pinned" : "Pin", CustomMinimumSize = new Vector2(80, 0), TooltipText = w.Pinned ? "Has its own button in the top bar. Click to move it into the Mods dropdown." : "Click to give it its own button in the top bar." });
                pin.Pressed += () => _reg.SetPinned(win, !win.Pinned);
                row.AddChild(pin);
            }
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
