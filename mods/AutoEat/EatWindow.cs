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

        box.AddChild(Text("Eats your selected food when your health drops below the limit, while fighting, thieving or doing anything else that can hurt you. Pick a favorite food here. The limits, what to eat and how much are in the Mods window (F1).", 13, Muted));
        _sw = gs.Button(new Button { CustomMinimumSize = new Vector2(0, 44) });
        _sw.AddThemeFontSizeOverride("font_size", 18);
        _sw.Pressed += () => { _ctx.Settings.SetBool("enabled", !_ctx.Settings.GetBool("enabled")); Refresh(); };
        box.AddChild(_sw);
        var favRow = new HBoxContainer(); favRow.AddThemeConstantOverride("separation", 8);
        favRow.AddChild(Text("Favorite food:", 14, Cream).WithMin(0));
        _fav = gs.Button(new OptionButton { CustomMinimumSize = new Vector2(260, 34), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _fav.ItemSelected += i => { if (i >= 0 && i < _favIds.Count) { _eater.SetFavorite(_favIds[(int)i]); Refresh(); } };
        favRow.AddChild(_fav); box.AddChild(favRow);
        _sum = Text("", 13, Muted); box.AddChild(_sum);
        _status = Text("", 14, Cream); box.AddChild(_status);
        _last = Text("", 13, new Color(0.56f, 0.82f, 0.54f)); box.AddChild(_last);
        _stats = Text("", 13, Muted); box.AddChild(_stats);
        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        _panel = holder;
    }

    public void Refresh()
    {
        if (!Visible) return;
        _sw.Text = _ctx.Settings.GetBool("enabled") ? "Auto eat: ON (click to turn off)" : "Auto eat: OFF (click to turn on)";
        _status.Text = _eater.Status;
        var st = _ctx.Settings;
        _sum.Text = $"Food: {Eater.Picks[st.GetChoice("pick")]}.  Amount: {Eater.Amounts[st.GetChoice("amount")]}" + (st.GetChoice("amount") == 1 ? $" ({st.GetNumber("target"):0}%)" : "") + $".\nEats below: fighting {st.GetNumber("below_combat"):0}%, thieving {st.GetNumber("below_thieving"):0}%, other skills {st.GetNumber("below_other"):0}%" + (st.GetBool("idle") ? $", idle {st.GetNumber("below_idle"):0}%" : "") + ".";
        FillFavorites();
        _last.Text = _eater.Eaten == 0 ? "Nothing eaten yet this session." : $"Eaten this session: {_eater.Eaten}\nLast: {_eater.Last}";
        _stats.Text = _eater.Eaten == 0 ? "" : $"Health restored: {_eater.Healed:N0}\n" + string.Join("   ·   ", _eater.ByFood.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Key} x{k.Value}"));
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

internal static class LabelExt { public static Label WithMin(this Label l, float w) { l.CustomMinimumSize = new Vector2(w, 0); l.AutowrapMode = TextServer.AutowrapMode.Off; return l; } }
