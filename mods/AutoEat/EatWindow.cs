using Godot;
using MelvorMods;

namespace AutoEat;

/// <summary>The Auto Eat window (F4): the on/off switch and what it has been doing. The limits live in the Mods window.</summary>
internal sealed class EatWindow
{
    private readonly IModContext _ctx; private readonly Eater _eater;
    private Control? _panel;
    private Label _status = null!, _last = null!;
    private Button _sw = null!;
    private static readonly Color Cream = new(0.93f, 0.89f, 0.78f), Muted = new(0.66f, 0.64f, 0.58f);

    public EatWindow(IModContext ctx, Eater eater) { _ctx = ctx; _eater = eater; }

    private bool Visible => _panel != null && GodotObject.IsInstanceValid(_panel) && _ctx.GameStyle.IsModalOpen(_panel);
    public void Dispose() { if (_panel != null && GodotObject.IsInstanceValid(_panel)) { _ctx.GameStyle.CloseModal(_panel); _panel.QueueFree(); } _panel = null; }

    public void Toggle()
    {
        Ensure();
        if (Visible) _ctx.GameStyle.CloseModal(_panel!); else { Refresh(); _ctx.GameStyle.OpenModal(_panel!); }
    }

    private static Label Text(string t, int size, Color c)
    {
        var l = new Label { Text = t, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420, 0) };
        l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", c); return l;
    }

    private void Ensure()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) return;
        var gs = _ctx.GameStyle;
        var holder = new VBoxContainer { CustomMinimumSize = new Vector2(500, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        holder.AddThemeConstantOverride("separation", -18);
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(gs.Ribbon("Auto Eat")); holder.AddChild(ribbonRow);
        var back = new PanelContainer(); back.AddThemeStyleboxOverride("panel", gs.Backing());
        var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", gs.Panel());
        var margin = new MarginContainer(); foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18); margin.AddThemeConstantOverride("margin_top", 26);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 10);
        var head = new HBoxContainer(); var close = gs.CloseButton(); close.Pressed += Toggle;
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); head.AddChild(close); box.AddChild(head);

        box.AddChild(Text("Eats your selected food when your health drops below the limit, while fighting, thieving or doing anything else that can hurt you. Change the limit and where it applies in the Mods window (F1).", 13, Muted));
        _sw = gs.Button(new Button { CustomMinimumSize = new Vector2(0, 44) });
        _sw.AddThemeFontSizeOverride("font_size", 18);
        _sw.Pressed += () => { _ctx.Settings.SetBool("enabled", !_ctx.Settings.GetBool("enabled")); Refresh(); };
        box.AddChild(_sw);
        _status = Text("", 14, Cream); box.AddChild(_status);
        _last = Text("", 13, new Color(0.56f, 0.82f, 0.54f)); box.AddChild(_last);
        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        _panel = holder;
    }

    public void Refresh()
    {
        if (!Visible) return;
        _sw.Text = _ctx.Settings.GetBool("enabled") ? "Auto eat: ON (click to turn off)" : "Auto eat: OFF (click to turn on)";
        _status.Text = _eater.Status;
        _last.Text = _eater.Eaten == 0 ? "Nothing eaten yet this session." : $"Eaten this session: {_eater.Eaten}\nLast: {_eater.Last}";
    }
}
