using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Data.Items;
using MelvorMods;

namespace AutoFarm;

/// <summary>
/// Looks at the farming plots a few times a second and does what the settings say: harvest, water, compost, plant the seed the
/// plot's strategy picks, and buy the next plot. Plots where the game's own automation switch is on for an action are left alone
/// for that action. Runs on the main thread (called from the frame hook).
/// </summary>
internal sealed class Farmer
{
    private const int EveryFrames = 30;           // about twice a second
    private const long CooldownMs = 4000;         // after acting on a plot, leave it alone briefly in case the game has not updated yet
    private const int MinFreeSlots = 2;           // do not harvest into a full bank
    private readonly IModContext _ctx; private readonly Settings _s;
    private readonly Dictionary<string, long> _cool = new();
    private readonly Dictionary<string, (long Last, int Missed)> _seen = new();
    private int _frames;
    public string Status { get; private set; } = "Off";
    public readonly List<string> Activity = new();
    public event Action? Changed;

    public Farmer(IModContext ctx, Settings s) { _ctx = ctx; _s = s; }

    public void Frame()
    {
        if (++_frames % EveryFrames != 0) return;
        if (!_s.Enabled) { SetStatus("Off"); return; }
        if (_ctx.CurrentGame is not Game g) { SetStatus("Open a character first."); return; }
        try { Pass(g); }
        catch (Exception ex) { Swallowed("pass", ex); }
    }

    private void SetStatus(string t) { if (t != Status) { Status = t; Changed?.Invoke(); } }

    private void Note(string t)
    {
        _ctx.Log.Info("auto-farm: " + t);
        Activity.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + t); if (Activity.Count > 40) Activity.RemoveAt(Activity.Count - 1);
        Changed?.Invoke();
    }

    /// <summary>Log an error we carry on from: the first one at once, then at most one line a minute per place.</summary>
    private void Swallowed(string where, Exception ex)
    {
        long now = Environment.TickCount64; int missed = 0;
        if (_seen.TryGetValue(where, out var s)) { if (now - s.Last < 60000) { _seen[where] = (s.Last, s.Missed + 1); return; } missed = s.Missed; }
        _seen[where] = (now, 0);
        _ctx.Log.Warn($"auto-farm {where}: {ex.GetType().Name}: {ex.Message}" + (missed > 0 ? $" ({missed} more)" : ""));
    }

    public static FarmingPassiveComponent? Component(Game g) => g.Entities.GetAllObjects().OfType<FarmingEntity>().FirstOrDefault()?.Passive;
    public static BankEntity? Bank(Game g) => g.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault();

    private void Pass(Game g)
    {
        var c = Component(g); var bank = Bank(g);
        if (c == null || bank == null) { SetStatus("Farming is not available on this character."); return; }
        long now = Environment.TickCount64; int acted = 0, growing = 0, waiting = 0;
        string? blocked = null;
        int free = bank.Inventory.MaxStacks - bank.Inventory.StackCount;
        foreach (var cat in c.ActiveCategories.Values)
        {
            foreach (var p in cat.Plots)
            {
                string id = p.Plot.LocalId;
                try
                {
                    if (!p.IsPurchased)
                    {
                        if (_s.BuyPlots && p.State.CanPurchase && Ready(id, now)) { p.Purchase(); Acted(id, now); acted++; Note($"bought {p.Plot.DisplayName}"); }
                        continue;
                    }
                    if (!Ready(id, now)) { waiting++; continue; }
                    string name = p.Plot.DisplayName.ToString();
                    if (_s.Harvest && !p.AutoHarvest && p.CanHarvest)
                    {
                        if (free < MinFreeSlots) blocked = "Bank is almost full: not harvesting.";
                        else { var pr = p.ReadyToHarvestProduct; string what = $"{pr.Quantity} {pr.Item.DisplayName}"; p.Harvest(); Acted(id, now); acted++; Note($"harvested {name}: {what}"); }
                    }
                    if (_s.Water && !p.AutoWater && p.CanWater) { p.Water(); Acted(id, now); acted++; Note($"watered {name}"); }
                    if (_s.Replant && !p.AutoPlant && p.CanPlant)
                    {
                        if (_s.Compost && !p.AutoCompost && p.CanCompost && TryCompost(g, bank, p)) { acted++; Note($"composted {name}"); }
                        var planted = TryPlant(g, bank, cat, p, out string why);
                        if (planted != null) { Acted(id, now); acted++; Note($"planted {planted} in {name}"); }
                        else if (why != "") blocked ??= $"{name}: {why}";
                    }
                    if (p.State.Timer != null || p.PlantedRecipe != null) growing++;
                }
                catch (Exception ex) { Swallowed("plot " + id, ex); }
            }
        }
        SetStatus(blocked ?? (acted > 0 ? "Working…" : growing > 0 ? $"Watching {growing} growing plot{(growing == 1 ? "" : "s")}." : "Nothing to do."));
    }

    private bool Ready(string id, long now) => !_cool.TryGetValue(id, out var until) || now >= until;
    private void Acted(string id, long now) => _cool[id] = now + CooldownMs;

    private bool TryCompost(Game g, BankEntity bank, ActiveFarmingPlot p)
    {
        if (_s.CompostId == "" || !g.Data.TryGetObject<Item>(_s.CompostId, out var item) || item == null) return false;
        if (bank.Inventory.GetQuantity(item) <= 0) return false;
        p.SelectCompost(item);
        if (!p.CanCompost) return false;
        p.Compost(); return true;
    }

    /// <summary>Plants what the plot's strategy picks. Returns the name planted, or null (with a reason when something is worth telling the user).</summary>
    private string? TryPlant(Game g, BankEntity bank, ActiveFarmingCategory cat, ActiveFarmingPlot p, out string why)
    {
        why = "";
        var rule = _s.RuleFor(p.Plot.LocalId);
        var strat = rule.Strategy == Strategy.Default ? _s.Default : rule.Strategy;
        if (strat == Strategy.Off) return null;
        foreach (var r in Strategies.Order(cat.Recipes.ToList(), strat, rule.RecipeId, bank))
        {
            p.SelectRecipe(r);
            if (p.CanPlantSelectedRecipe()) { p.Plant(); return r.DisplayName.ToString(); }
            if (strat == Strategy.Fixed) { why = $"cannot plant {r.DisplayName} (level, seeds or gold missing?)"; return null; }
        }
        why = "nothing in the list can be planted right now (seeds or level missing?)";
        return null;
    }
}
