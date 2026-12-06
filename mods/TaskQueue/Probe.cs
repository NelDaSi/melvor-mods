using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Fishing;
using MelvorMods;

namespace TaskQueue;

/// <summary>Dev aid: once a Game exists, logs what we can see of it, once.</summary>
internal sealed class Probe
{
    private readonly IModContext _ctx;
    private bool _done;
    private int _n;
    public Probe(IModContext ctx) { _ctx = ctx; ctx.Frame += OnFrame; }

    private void OnFrame()
    {
        if (_done || ++_n % 60 != 0) return;
        if (_ctx.CurrentGame is not Game g) return;
        _done = true;
        try { Run(g); } catch (Exception ex) { _ctx.Log.Error("probe failed", ex); }
    }

    private void Run(Game g)
    {
        _ctx.Log.Info($"PROBE game found: character={g.CharacterName} saveLoaded={g.IsSaveLoaded}");
        foreach (var e in g.Entities.GetAllObjects()) _ctx.Log.Info($"PROBE entity {e.GetType().Name} id={e.LocalId}");
        var wc = g.Entities.GetAllObjects().OfType<WoodcuttingEntity>().First();
        _ctx.Log.Info($"PROBE woodcutting level={wc.Experience.Level} started={wc.Action.IsStarted}");
        foreach (var kv in wc.Action.Trees)
            _ctx.Log.Info($"PROBE tree key={kv.Key} name={kv.Value.Recipe.DisplayName} product={kv.Value.Recipe.Product.Item.LocalId} have={wc.Action.Inventory.GetQuantity(kv.Value.Recipe.Product.Item)}");
        var mn = g.Entities.GetAllObjects().OfType<MiningEntity>().First();
        _ctx.Log.Info($"PROBE mining level={mn.Experience.Level}");
        foreach (var kv in mn.Action.Rocks)
            _ctx.Log.Info($"PROBE rock key={kv.Key} name={kv.Value.Recipe.DisplayName} product={kv.Value.Recipe.Product.Item.LocalId}");
        var fs = g.Entities.GetAllObjects().OfType<FishingEntity>().First();
        _ctx.Log.Info($"PROBE fishing level={fs.Experience.Level}");
        _ctx.Log.Info($"PROBE active actions={g.ActionManager.ActiveActions.Count}");
    }
}
