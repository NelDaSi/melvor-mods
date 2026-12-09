using Godot;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities.Farming;
using MelvorMods;

namespace AutoFarm;

/// <summary>The Auto Farm window (F8): the on/off switch, what to automate, how seeds are chosen, and one row per plot.</summary>
internal sealed class FarmWindow
{
    private readonly IModContext _ctx; private readonly Settings _s; private readonly Farmer _farmer;
    private Control? _panel;
    private CheckBox _on = null!, _harvest = null!, _replant = null!, _water = null!, _compost = null!, _buy = null!;
    private OptionButton _compostPick = null!, _default = null!;
    private Label _status = null!, _log = null!, _hint = null!;
    private VBoxContainer _rows = null!;
    private readonly Dictionary<string, Label> _state = new();
    private string _built = "";
    private List<(string Id, string Name)> _composts = new();
    private static readonly Color Cream = new(0.93f, 0.89f, 0.78f), Muted = new(0.66f, 0.64f, 0.58f), Gold = new(0.95f, 0.78f, 0.35f), Green = new(0.56f, 0.82f, 0.54f);

    public FarmWindow(IModContext ctx, Settings s, Farmer f) { _ctx = ctx; _s = s; _farmer = f; }

    public bool Visible => _panel != null && GodotObject.IsInstanceValid(_panel) && _ctx.GameStyle.IsModalOpen(_panel);
    public void Dispose() { if (_panel != null && GodotObject.IsInstanceValid(_panel)) { _ctx.GameStyle.CloseModal(_panel); _panel.QueueFree(); } _panel = null; }

    public void Toggle()
    {
        Ensure();
        if (Visible) _ctx.GameStyle.CloseModal(_panel!);
        else { _built = ""; Refresh(); _ctx.GameStyle.OpenModal(_panel!); }
    }

    private void Save() => _s.Save(m => _ctx.Log.Warn("auto-farm: " + m));

    private Label Text(string t, int size = 14, Color? c = null, bool wrap = false)
    {
        var l = new Label { Text = t, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off, CustomMinimumSize = new Vector2(wrap ? 300 : 0, 0) };
        if (wrap) l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", c ?? Cream); return l;
    }

    private CheckBox Check(string text, string tip, bool on, Action<bool> set)
    {
        var c = new CheckBox { Text = text, ButtonPressed = on, TooltipText = tip };
        c.AddThemeFontSizeOverride("font_size", 14); c.AddThemeColorOverride("font_color", Cream);
        c.Toggled += v => { set(v); Save(); Refresh(); }; return c;
    }

    private void Ensure()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) return;
        var gs = _ctx.GameStyle;
        var holder = new VBoxContainer { CustomMinimumSize = new Vector2(720, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        holder.AddThemeConstantOverride("separation", -18);
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(gs.Ribbon("Auto Farm")); holder.AddChild(ribbonRow);
        var back = new PanelContainer(); back.AddThemeStyleboxOverride("panel", gs.Backing());
        var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", gs.Panel());
        var margin = new MarginContainer(); foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18); margin.AddThemeConstantOverride("margin_top", 26);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 10);

        var head = new HBoxContainer(); var close = gs.CloseButton(); close.Pressed += Toggle;
        _on = Check("Auto-farm is OFF", "Harvests, waters, composts and replants your plots for you while this is on.", _s.Enabled, v => _s.Enabled = v);
        _on.AddThemeFontSizeOverride("font_size", 18);
        head.AddChild(_on); head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); head.AddChild(close); box.AddChild(head);
        _status = Text("", 14, Muted, true); box.AddChild(_status);

        var what = new HBoxContainer(); what.AddThemeConstantOverride("separation", 14);
        _harvest = Check("Harvest", "Harvest plots as soon as they are ready (skipped when the bank is almost full).", _s.Harvest, v => _s.Harvest = v);
        _replant = Check("Replant", "Plant a new crop in an empty plot, chosen by the plot's seed rule below.", _s.Replant, v => _s.Replant = v);
        _water = Check("Water", "Water growing plots whenever the game allows it.", _s.Water, v => _s.Water = v);
        _compost = Check("Compost", "Put the compost you pick on a plot just before planting it (only if you have some).", _s.Compost, v => _s.Compost = v);
        _buy = Check("Buy plots", "Buy the next plot as soon as you can afford it. This spends gold with no limit.", _s.BuyPlots, v => _s.BuyPlots = v);
        foreach (var c in new Control[] { _harvest, _replant, _water, _compost, _buy }) what.AddChild(c);
        box.AddChild(what);

        var comp = new HBoxContainer(); comp.AddThemeConstantOverride("separation", 8);
        comp.AddChild(Text("Compost to use:", 14)); _compostPick = gs.Button(new OptionButton { CustomMinimumSize = new Vector2(240, 34) });
        _compostPick.ItemSelected += i => { if (i >= 0 && i < _composts.Count) { _s.CompostId = _composts[(int)i].Id; Save(); } };
        comp.AddChild(_compostPick); box.AddChild(comp);

        var def = new HBoxContainer(); def.AddThemeConstantOverride("separation", 8);
        def.AddChild(Text("Plant by default:", 14)); _default = gs.Button(new OptionButton { CustomMinimumSize = new Vector2(240, 34) });
        var defs = Strategies.All.Where(a => a.S is not (Strategy.Default or Strategy.Fixed)).ToList();
        foreach (var d in defs) _default.AddItem(d.Label);
        _default.Select(Math.Max(0, defs.FindIndex(d => d.S == _s.Default)));
        _default.ItemSelected += i => { _s.Default = defs[(int)i].S; Save(); ShowHint(_s.Default); };
        def.AddChild(_default); box.AddChild(def);
        _hint = Text("", 13, Muted, true); box.AddChild(_hint); ShowHint(_s.Default);

        box.AddChild(Text("PLOTS", 12, Gold));
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 250), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _rows.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_rows); box.AddChild(scroll);

        box.AddChild(Text("RECENT", 12, Gold));
        _log = Text("", 12, Muted, true); box.AddChild(_log);

        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        _panel = holder;
    }

    private void ShowHint(Strategy s) => _hint.Text = Strategies.All.First(a => a.S == s).Hint;

    /// <summary>Update the status, the plot rows and the recent-actions list. Plot rows are only rebuilt when the set of plots changes.</summary>
    public void Refresh()
    {
        if (!Visible) return;
        _status.Text = _farmer.Status;
        _on.Text = _s.Enabled ? "Auto-farm is ON" : "Auto-farm is OFF"; _on.ButtonPressed = _s.Enabled;
        _log.Text = _farmer.Activity.Count == 0 ? "Nothing yet." : string.Join("\n", _farmer.Activity.Take(6));
        if (_ctx.CurrentGame is not Game g) return;
        var c = Farmer.Component(g); if (c == null) return;
        var bank = Farmer.Bank(g);

        // compost list
        var composts = c.CompostItems.Select(i => (i.Id, i.DisplayName.ToString())).ToList();
        if (!composts.SequenceEqual(_composts))
        {
            _composts = composts; _compostPick.Clear();
            foreach (var cp in composts) _compostPick.AddItem($"{cp.Item2}  ({(bank == null ? 0 : QtyOf(g, bank, cp.Id))} owned)");
            int sel = composts.FindIndex(x => x.Id == _s.CompostId); if (sel < 0 && composts.Count > 0) { sel = 0; _s.CompostId = composts[0].Id; }
            if (sel >= 0) _compostPick.Select(sel);
        }

        string key = string.Join("|", c.ActiveCategories.Values.SelectMany(cat => cat.Plots.Select(p => p.Plot.LocalId + (p.IsPurchased ? "+" : "-"))));
        if (key != _built) { _built = key; Rebuild(c); }
        foreach (var cat in c.ActiveCategories.Values)
            foreach (var p in cat.Plots)
                if (_state.TryGetValue(p.Plot.LocalId, out var lbl)) lbl.Text = StateText(p);
    }

    private static int QtyOf(Game g, GamesByMalcs.Melvor2.Entities.Bank.BankEntity bank, string id)
        => g.Data.TryGetObject<GamesByMalcs.Melvor2.Data.Items.Item>(id, out var it) && it != null ? bank.Inventory.GetQuantity(it) : 0;

    private static string StateText(ActiveFarmingPlot p)
    {
        try
        {
            if (!p.IsPurchased) return p.State.CanPurchase ? "Locked (can buy)" : "Locked";
            if (p.CanHarvest) return "Ready to harvest";
            if (p.PlantedRecipe != null) { var pr = p.State.Timer?.Progress ?? 0; return $"Growing {p.PlantedRecipe.DisplayName}" + (pr > 0 ? $"  {(pr <= 1 ? pr * 100 : pr):0}%" : ""); }
            return "Empty";
        }
        catch { return "?"; }
    }

    private void Rebuild(FarmingPassiveComponent c)
    {
        foreach (var ch in _rows.GetChildren()) { _rows.RemoveChild(ch); ch.QueueFree(); }
        _state.Clear();
        var gs = _ctx.GameStyle;
        foreach (var cat in c.ActiveCategories.Values)
        {
            if (!cat.Plots.Any(p => p.IsPurchased)) continue;
            _rows.AddChild(Text(cat.Data.DisplayName.ToString(), 13, Gold));
            var recipes = cat.Recipes.ToList();
            foreach (var p in cat.Plots.Where(p => p.IsPurchased))
            {
                string id = p.Plot.LocalId; var rule = _s.RuleFor(id);
                var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
                var name = Text(p.Plot.DisplayName.ToString(), 14); name.CustomMinimumSize = new Vector2(110, 0); row.AddChild(name);
                var st = Text(StateText(p), 13, Muted); st.CustomMinimumSize = new Vector2(190, 0); _state[id] = st; row.AddChild(st);
                var strat = gs.Button(new OptionButton { CustomMinimumSize = new Vector2(190, 32) });
                foreach (var a in Strategies.All) strat.AddItem(a.Label);
                strat.Select(Array.FindIndex(Strategies.All, a => a.S == rule.Strategy));
                var seed = gs.Button(new OptionButton { CustomMinimumSize = new Vector2(170, 32), Visible = rule.Strategy == Strategy.Fixed });
                foreach (var r in recipes) seed.AddItem(r.DisplayName.ToString());
                int si = recipes.FindIndex(r => r.LocalId == rule.RecipeId); if (si >= 0) seed.Select(si); else if (recipes.Count > 0 && rule.Strategy == Strategy.Fixed) { seed.Select(0); _s.EnsureRule(id).RecipeId = recipes[0].LocalId; }
                strat.ItemSelected += i =>
                {
                    var sNew = Strategies.All[(int)i].S; var rr = _s.EnsureRule(id); rr.Strategy = sNew;
                    if (sNew == Strategy.Fixed && rr.RecipeId == "" && recipes.Count > 0) { rr.RecipeId = recipes[Math.Max(0, seed.Selected)].LocalId; }
                    seed.Visible = sNew == Strategy.Fixed; Save();
                };
                seed.ItemSelected += i => { _s.EnsureRule(id).RecipeId = recipes[(int)i].LocalId; Save(); };
                row.AddChild(strat); row.AddChild(seed); _rows.AddChild(row);
            }
        }
        if (_rows.GetChildCount() == 0) _rows.AddChild(Text("No plots yet. Buy one in the game's Farming page, or switch on \"Buy plots\".", 13, Muted, true));
    }
}
