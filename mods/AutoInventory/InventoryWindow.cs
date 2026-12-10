using Godot;
using MelvorMods;

namespace AutoInventory;

/// <summary>The Auto Inventory window (F10): what a tidy would do per category, and the Tidy now button.</summary>
internal sealed class InventoryWindow
{
    private readonly IModContext _ctx; private readonly Organizer _org; private readonly Func<bool> _sort;
    private Control? _panel;
    private Label _status = null!, _plan = null!;
    private string _last = "";
    private static readonly Color Cream = new(0.93f, 0.89f, 0.78f), Muted = new(0.66f, 0.64f, 0.58f);

    public InventoryWindow(IModContext ctx, Organizer org, Func<bool> sort) { _ctx = ctx; _org = org; _sort = sort; }

    private bool Visible => _panel != null && GodotObject.IsInstanceValid(_panel) && _ctx.GameStyle.IsModalOpen(_panel);
    public void Dispose() { if (_panel != null && GodotObject.IsInstanceValid(_panel)) { _ctx.GameStyle.CloseModal(_panel); _panel.QueueFree(); } _panel = null; }

    public void Toggle()
    {
        Ensure();
        if (Visible) _ctx.GameStyle.CloseModal(_panel!); else { Refresh(true); _ctx.GameStyle.OpenModal(_panel!); }
    }

    public void Report(string text) { _last = text; Refresh(true); }

    private static Label Text(string t, int size, Color c, bool wrap = true)
    {
        var l = new Label { Text = t, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off, CustomMinimumSize = new Vector2(wrap ? 420 : 0, 0) };
        l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", c); return l;
    }

    private void Ensure()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) return;
        var gs = _ctx.GameStyle;
        var holder = new VBoxContainer { CustomMinimumSize = new Vector2(500, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        holder.AddThemeConstantOverride("separation", -18);
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(gs.Ribbon("Auto Inventory")); holder.AddChild(ribbonRow);
        var back = new PanelContainer(); back.AddThemeStyleboxOverride("panel", gs.Backing());
        var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", gs.Panel());
        var margin = new MarginContainer(); foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18); margin.AddThemeConstantOverride("margin_top", 26);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 10);
        var head = new HBoxContainer(); var close = gs.CloseButton(); close.Pressed += Toggle;
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); head.AddChild(close); box.AddChild(head);

        box.AddChild(Text("Sorts the bank into a tab for each kind of item. Tidy now moves everything into fresh category tabs, and removes the tabs that end up empty. Switch on Auto-file in the Mods window to keep it that way as new items arrive.", 13, Muted));
        _plan = Text("", 14, Cream); box.AddChild(_plan);
        var tidy = gs.Button(new Button { Text = "Tidy now", CustomMinimumSize = new Vector2(0, 44) });
        tidy.AddThemeFontSizeOverride("font_size", 18);
        tidy.Pressed += () => { try { _last = _org.Tidy(everything: true, sort: _sort()); } catch (Exception ex) { _ctx.Log.Error("auto-inventory: tidy failed", ex); _last = "Something went wrong: " + ex.Message; } Refresh(true); };
        box.AddChild(tidy);
        _status = Text("", 13, new Color(0.56f, 0.82f, 0.54f)); box.AddChild(_status);
        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        _panel = holder;
    }

    public void Refresh(bool force = false)
    {
        if (!Visible) return;
        _status.Text = _last;
        var p = _org.Preview();
        if (p.Total == 0) { _plan.Text = "Open a character to see the bank."; return; }
        var lines = Classifier.All.Where(c => p.Counts.ContainsKey(c.Id)).Select(c => $"{c.Tab}: {p.Counts[c.Id]}");
        _plan.Text = $"{p.Total} stacks in the bank.\n" + string.Join("   ·   ", lines) + (p.Unmatched > 0 ? $"\nStay in the backpack: {p.Unmatched}" : "");
    }
}
