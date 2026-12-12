using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Data.Items;
using MelvorMods;

namespace AutoEat;

/// <summary>Watches your health and eats the selected combat food when it drops below the limit you set.</summary>
internal sealed class Eater
{
    private readonly IModContext _ctx;
    private long _next;
    private int _frames;
    public int Eaten { get; private set; }
    public string Status { get; private set; } = "Open a character to start.";
    public string Last { get; private set; } = "";

    public Eater(IModContext ctx) { _ctx = ctx; }

    private bool On(string k) => _ctx.Settings.GetBool(k);

    /// <summary>Per frame. Checks about ten times a second.</summary>
    public void Frame()
    {
        if (++_frames % 6 != 0) return;
        if (_ctx.CurrentGame is not Game g) { Status = "Open a character to start."; return; }
        if (!On("enabled")) { Status = "Off."; return; }
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();
        if (cb == null) { Status = "No combat entity yet."; return; }

        var active = g.ActionManager.ActiveActions.FirstOrDefault();
        string kind = active is CombatActionComponent ? "combat" : active is ThievingActionComponent ? "thieving" : active == null ? "idle" : "other";
        var hp = active is ThievingActionComponent th && th.Health != null ? th.Health : cb.Player.Health;
        if (hp.Max <= 0 || hp.Current <= 0) { Status = "Waiting."; return; }

        bool allowed = kind switch { "combat" => On("combat"), "thieving" => On("thieving"), "other" => On("other"), _ => On("idle") };
        double pct = 100.0 * hp.Current / hp.Max;
        double limit = _ctx.Settings.GetNumber("below");
        var food = cb.Food;
        if (!allowed) { Status = $"Watching: {kind} is switched off. HP {pct:0}%."; return; }

        var sel = food.SelectedFood;
        if (sel == null || food.Inventory.GetQuantity(sel.Item) <= 0) { sel = On("pick") ? PickFood(food) : null; }
        if (sel == null) { Status = $"No food to eat. HP {pct:0}%."; return; }
        int have = food.Inventory.GetQuantity(sel.Item);
        Status = $"Watching ({kind}). HP {pct:0}%, eats below {limit:0}%. {sel.Item.DisplayName} x{have}.";

        if (pct >= limit) return;
        long now = Environment.TickCount64; if (now < _next) return;
        // don't waste a bite: wait until the food's healing fits in what's missing, unless health is already critically low
        int heal = food.Stats?.Healing?.Value ?? 0, missing = hp.Max - hp.Current;
        if (On("fit") && heal > 0 && missing < heal && pct >= _ctx.Settings.GetNumber("critical")) return;
        _next = now + (long)(_ctx.Settings.GetNumber("delay") * 1000);
        try
        {
            int before = hp.Current;
            food.ManualEat();
            Eaten++; Last = $"{DateTime.Now:HH:mm:ss}  ate {sel.Item.DisplayName} at {pct:0}% HP ({before} -> {hp.Current}), {kind}";
            _ctx.Log.Info("auto-eat: " + Last);
        }
        catch (Exception ex) { _ctx.Log.Error("auto-eat: could not eat", ex); }
    }

    /// <summary>The best food in the bank (most healing) becomes the selected food, so the next one is ready when a stack runs out.</summary>
    private FoodItem? PickFood(CombatFoodComponent food)
    {
        Item? best = null; int bestHeal = -1;
        foreach (var s in food.Inventory.Stacks)
        {
            if (s.Quantity <= 0 || s.IsPlaceholder) continue;
            if (!s.Item.Capabilities.TryGet<FoodCapability>(out var fc)) continue;
            if (fc.BaseHealing > bestHeal) { best = s.Item; bestHeal = fc.BaseHealing; }
        }
        if (best == null) return null;
        try { food.SelectFood(best); } catch (Exception ex) { _ctx.Log.Error("auto-eat: could not select food", ex); return null; }
        return food.SelectedFood;
    }
}
