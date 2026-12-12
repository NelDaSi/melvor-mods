using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Thieving;
using MelvorMods;

namespace AutoEat;

/// <summary>Watches your health and eats food when it drops below the limit for what you are doing.</summary>
internal sealed class Eater
{
    public static readonly string[] Picks = { "Favorite first", "Strongest first", "Weakest that fits", "Most plentiful", "Least plentiful" };
    public static readonly string[] Amounts = { "One piece", "Until health is at the target", "Fill the health bar" };

    private readonly IModContext _ctx;
    private readonly string _favFile;
    private long _next;
    private int _frames;
    private bool _burst;
    public int Eaten { get; private set; }
    public long Healed { get; private set; }
    public Dictionary<string, int> ByFood { get; } = new();
    public string Status { get; private set; } = "Open a character to start.";
    public string Last { get; private set; } = "";
    /// <summary>Id of the favorite food, "" for none.</summary>
    public string Favorite { get; private set; } = "";

    public Eater(IModContext ctx)
    {
        _ctx = ctx; _favFile = Path.Combine(ctx.DataDirectory, "favorite.txt");
        try { if (File.Exists(_favFile)) Favorite = File.ReadAllText(_favFile).Trim(); } catch { }
    }

    public void SetFavorite(string id)
    {
        Favorite = id;
        try { Directory.CreateDirectory(_ctx.DataDirectory); File.WriteAllText(_favFile, id); } catch (Exception ex) { _ctx.Log.Warn("auto-eat: could not save the favorite: " + ex.Message); }
    }

    private bool On(string k) => _ctx.Settings.GetBool(k);
    private double Num(string k) => _ctx.Settings.GetNumber(k);

    /// <summary>The foods in the bank (name, id, base healing, how many), best healing first. Empty without a character.</summary>
    public List<(Item Item, int Heal, int Qty)> Foods()
    {
        var list = new List<(Item, int, int)>();
        if (_ctx.CurrentGame is not Game g) return list;
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); if (cb == null) return list;
        foreach (var s in cb.Food.Inventory.Stacks)
            if (s.Quantity > 0 && !s.IsPlaceholder && s.Item.Capabilities.TryGet<FoodCapability>(out var fc)) list.Add((s.Item, fc.BaseHealing, s.Quantity));
        return list.OrderByDescending(x => x.Item2).ToList();
    }

    /// <summary>Per frame. Checks about ten times a second.</summary>
    public void Frame()
    {
        if (++_frames % 6 != 0) return;
        if (_ctx.CurrentGame is not Game g) { Status = "Open a character to start."; return; }
        if (!On("enabled")) { Status = "Off."; _burst = false; return; }
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();
        if (cb == null) { Status = "No combat entity yet."; return; }

        var active = g.ActionManager.ActiveActions.FirstOrDefault();
        string kind = active is CombatActionComponent ? "combat" : active is ThievingActionComponent ? "thieving" : active == null ? "idle" : "other";
        var hp = active is ThievingActionComponent th && th.Health != null ? th.Health : cb.Player.Health;
        if (hp.Max <= 0 || hp.Current <= 0) { Status = "Waiting."; _burst = false; return; }

        string key = kind == "other" ? "other" : kind;
        double pct = 100.0 * hp.Current / hp.Max, limit = Num("below_" + key);
        if (!On(key)) { Status = $"Watching: {kind} is switched off. HP {pct:0}%."; _burst = false; return; }

        var food = cb.Food; var foods = Foods();
        if (foods.Count == 0) { Status = $"No food to eat. HP {pct:0}%."; _burst = false; return; }
        Status = $"Watching ({kind}). HP {pct:0}%, eats below {limit:0}%. {foods.Sum(f => f.Qty):N0} food in the bank.";

        int amount = _ctx.Settings.GetChoice("amount");
        int missing = hp.Max - hp.Current;
        double critical = Num("critical");
        if (_burst)
        {   // already eating: carry on until the target is reached or the next bite would be wasted
            int nextHeal = HealOf(food, Pick(food, foods, missing, pct, critical)?.Heal ?? 0);
            bool done = amount == 1 ? pct >= Num("target") : missing <= 0 || (On("fit") && nextHeal > 0 && missing < nextHeal);
            if (amount == 0 || done) { _burst = false; return; }
        }
        else
        {
            if (pct >= limit) return;
            var first = Pick(food, foods, missing, pct, critical);
            int h = first == null ? 0 : HealOf(food, first.Value.Heal);
            // don't waste a bite: wait until the food's healing fits in what's missing, unless health is critical
            if (On("fit") && h > 0 && missing < h && pct >= critical) return;
        }

        long now = Environment.TickCount64; if (now < _next) return;
        var pick = Pick(food, foods, missing, pct, critical);
        if (pick == null) { Status = "The favorite food is out, and switching to other food is off."; _burst = false; return; }
        _next = now + (long)(Num("delay") * 1000);
        try
        {
            var prev = food.SelectedFood?.Item;   // the game's selected food (the Task Queue's food guard counts it): put it back afterwards
            if (prev != pick.Value.Item) food.SelectFood(pick.Value.Item);
            int before = hp.Current;
            food.ManualEat();
            if (prev != null && prev != pick.Value.Item && food.Inventory.GetQuantity(prev) > 0) food.SelectFood(prev);
            int gained = Math.Max(0, hp.Current - before);
            Eaten++; Healed += gained; var name = pick.Value.Item.DisplayName.ToString(); ByFood[name] = ByFood.GetValueOrDefault(name) + 1;
            Last = $"{DateTime.Now:HH:mm:ss}  ate {name} at {pct:0}% HP (+{gained}), {kind}";
            _ctx.Log.Info("auto-eat: " + Last);
            if (amount != 0) _burst = true;
        }
        catch (Exception ex) { _ctx.Log.Error("auto-eat: could not eat", ex); _burst = false; }
    }

    /// <summary>Healing of a food in practice: its base healing scaled by the player's healing bonuses (taken from the selected food).</summary>
    private static int HealOf(CombatFoodComponent food, int baseHeal)
    {
        var sel = food.SelectedFood; int selHeal = food.Stats?.Healing?.Value ?? 0;
        if (sel == null || selHeal <= 0 || sel.Food.BaseHealing <= 0) return baseHeal;
        return (int)Math.Round(baseHeal * (double)selHeal / sel.Food.BaseHealing);
    }

    /// <summary>Which food to eat next, by the chosen order. Below the critical level the strongest food is used.</summary>
    private (Item Item, int Heal, int Qty)? Pick(CombatFoodComponent food, List<(Item Item, int Heal, int Qty)> foods, int missing, double pct, double critical)
    {
        if (foods.Count == 0) return null;
        int mode = _ctx.Settings.GetChoice("pick");
        if (pct < critical && mode != 0) return foods[0];
        switch (mode)
        {
            case 0:
                if (Favorite != "" && foods.Any(f => f.Item.Id == Favorite)) return foods.First(f => f.Item.Id == Favorite);
                if (Favorite != "" && !On("fallback")) return null;
                return foods[0];
            case 1: return foods[0];
            case 2:
                var fits = foods.Where(f => HealOf(food, f.Heal) <= missing).ToList();
                return fits.Count > 0 ? fits[0] : foods[^1];
            case 3: return foods.OrderByDescending(f => f.Qty).First();
            default: return foods.OrderBy(f => f.Qty).First();
        }
    }
}
