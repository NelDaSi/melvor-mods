using Godot;
using MelvorMods;

namespace AutoEat;

/// <summary>The Auto Eat window (F4): the on/off switch and what it has been doing. The limits live in the Mods window.</summary>
internal sealed class EatWindow
{
    private readonly IModContext _ctx; private readonly Eater _eater;
    private Control? _panel;
    private Label _status = null!, _last = null!;
    private CheckBox _on = null!;
    private OptionButton _fav = null!;
    private Label _sum = null!, _stats = null!;
    private List<string> _favIds = new();
    private string _favShown = "\u0001"; private int _favCount = -1;
    private static readonly Color Cream = new(0.93f, 0.89f, 0.78f), Muted = new(0.66f, 0.64f, 0.58f);

    public EatWindow(IModContext ctx, Eater eater) { _ctx = ctx; _eater = eater; }

    private bool Visible => _panel != null && GodotObject.IsInstanceValid(_panel) && _ctx.GameStyle.IsModalOpen(_panel);
    public void Dispose() { if (_panel != null && GodotObject.IsInstanceValid(_panel)) { _ctx.GameStyle.CloseModal(_panel); _panel.QueueFree(); } _panel = null; }

    public void Toggle()
    {
        Ensure();
        if (Visible) _ctx.GameStyle.CloseModal(_panel!); else { Refresh(); _ctx.GameStyle.OpenModal(_panel!); }
    }

    private static readonly Color Gold = new(0.95f, 0.78f, 0.35f);

    private Label Text(string t, int size, Color c, bool wrap = false)
    {
        var l = new Label { Text = t, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off, CustomMinimumSize = new Vector2(wrap ? 300 : 0, 0) };
        if (wrap) l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", c); return l;
    }

    private void Ensure()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) return;
        var gs = _ctx.GameStyle;
        var holder = new VBoxContainer { CustomMinimumSize = new Vector2(560, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        holder.AddThemeConstantOverride("separation", -18);
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(gs.Ribbon("Auto Eat")); holder.AddChild(ribbonRow);
        var back = new PanelContainer(); back.AddThemeStyleboxOverride("panel", gs.Backing());
        var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", gs.Panel());
        var margin = new MarginContainer(); foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18); margin.AddThemeConstantOverride("margin_top", 26);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 10);

        var head = new HBoxContainer(); var close = gs.CloseButton(); close.Pressed += Toggle;
        _on = new CheckBox { Text = "Auto eat is OFF", TooltipText = "Eats for you when your health is low while this is on." };
        _on.AddThemeFontSizeOverride("font_size", 18); _on.AddThemeColorOverride("font_color", Cream);
        _on.Toggled += v => { _ctx.Settings.SetBool("enabled", v); Refresh(); };
        head.AddChild(_on); head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); head.AddChild(close); box.AddChild(head);
        _status = Text("", 14, Muted, true); box.AddChild(_status);

        var favRow = new HBoxContainer(); favRow.AddThemeConstantOverride("separation", 8);
        favRow.AddChild(Text("Favorite food:", 14, Cream));
        _fav = gs.Button(new OptionButton { CustomMinimumSize = new Vector2(300, 34) });
        _fav.ItemSelected += i => { if (i >= 0 && i < _favIds.Count) { _eater.SetFavorite(_favIds[(int)i]); Refresh(); } };
        favRow.AddChild(_fav); box.AddChild(favRow);
        box.AddChild(Text("The limits, which food to eat and how much are in the Mods window, on the Auto Eat page.", 12, Muted, true));

        box.AddChild(Text("SETTINGS", 12, Gold));
        _sum = Text("", 12, Muted, true); box.AddChild(_sum);
        box.AddChild(Text("RECENT", 12, Gold));
        _last = Text("", 12, Muted, true); box.AddChild(_last);
        _stats = Text("", 12, Muted, true); box.AddChild(_stats);
        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        _panel = holder;
    }

    public void Refresh()
    {
        if (!Visible) return;
        bool on = _ctx.Settings.GetBool("enabled");
        _on.Text = on ? "Auto eat is ON" : "Auto eat is OFF"; _on.SetPressedNoSignal(on);
        _status.Text = _eater.Status;
        var st = _ctx.Settings;
        _sum.Text = $"Food: {Eater.Picks[st.GetChoice("pick")]}.  Amount: {Eater.Amounts[st.GetChoice("amount")]}" + (st.GetChoice("amount") == 1 ? $" ({st.GetNumber("target"):0}%)" : "") + $".\nEats below: fighting {st.GetNumber("below_combat"):0}%, thieving {st.GetNumber("below_thieving"):0}%, other skills {st.GetNumber("below_other"):0}%" + (st.GetBool("idle") ? $", idle {st.GetNumber("below_idle"):0}%" : "") + ".";
        FillFavorites();
        _last.Text = _eater.Eaten == 0 ? "Nothing eaten yet this session." : $"Eaten this session: {_eater.Eaten}.  Health restored: {_eater.Healed:N0}.\nLast: {_eater.Last}";
        _stats.Text = _eater.Eaten == 0 ? "" : string.Join("   ·   ", _eater.ByFood.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Key} x{k.Value}"));
    }

    /// <summary>The favorite drop-down: "None" and every food in the bank, plus the current favorite even when it has run out.</summary>
    private void FillFavorites()
    {
        var foods = _eater.Foods();
        if (foods.Count == _favCount && _eater.Favorite == _favShown) return;
        _favCount = foods.Count; _favShown = _eater.Favorite;
        _fav.Clear(); _favIds = new() { "" }; _fav.AddItem("None (the game's selected food)");
        foreach (var f in foods) { _favIds.Add(f.Item.Id); _fav.AddItem($"{f.Item.DisplayName}  (heals {f.Heal}, have {f.Qty:N0})"); }
        if (_eater.Favorite != "" && !_favIds.Contains(_eater.Favorite)) { _favIds.Add(_eater.Favorite); _fav.AddItem(_eater.Favorite.Split(':').Last() + "  (none in the bank)"); }
        int sel = _favIds.IndexOf(_eater.Favorite); _fav.Select(sel < 0 ? 0 : sel);
    }
}
