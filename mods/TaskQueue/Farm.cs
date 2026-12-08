using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities.Farming;

namespace TaskQueue;

/// <summary>Farming plots for the phone page: what is growing, what is ready, and the plant / water / compost / harvest buttons.</summary>
public static class Farm
{
    private static FarmingPassiveComponent? Comp(Game g) => g.Entities.GetAllObjects().OfType<FarmingEntity>().FirstOrDefault()?.Passive;

    /// <summary>How many plots can be harvested now; -1 when there is no farming.</summary>
    public static int Ready(Game g)
    {
        var c = Comp(g); if (c == null) return -1;
        try { return c.ActivePlots.Values.Count(p => p.IsPurchased && p.CanHarvest); } catch { return -1; }
    }

    public static object? Info(Game g)
    {
        var c = Comp(g); if (c == null) return null;
        var plots = new List<object>();
        var recipes = new List<object>();
        try
        {
            foreach (var cat in c.ActiveCategories.Values)
            {
                foreach (var p in cat.Plots)
                {
                    object? growing = null, ready = null;
                    try
                    {
                        var rec = p.PlantedRecipe;
                        if (rec != null && !p.CanHarvest)
                        {
                            var t = p.State.Timer;
                            growing = new { name = rec.DisplayName.ToString(), icon = "i:" + rec.Product.Item.Id, progress = t?.Progress ?? 0, ms = t?.WaitTime ?? 0, regrows = p.State.RegrowsRemaining };
                        }
                        if (p.CanHarvest) { var pr = p.ReadyToHarvestProduct; ready = new { name = pr.Item.DisplayName.ToString(), icon = "i:" + pr.Item.Id, qty = pr.Quantity }; }
                    }
                    catch (Exception e) { Skills.Log?.Invoke("farm plot: " + e.Message); }
                    plots.Add(new
                    {
                        id = p.Plot.LocalId, name = p.Plot.DisplayName.ToString(), category = cat.Data.DisplayName.ToString(), bought = p.IsPurchased,
                        growing, ready, watered = p.IsWatered, compost = p.CurrentCompost?.Item.DisplayName.ToString(),
                        canPlant = p.CanPlant, canHarvest = p.CanHarvest, canWater = p.CanWater, canCompost = p.CanCompost, canBuy = p.State.CanPurchase,
                        picked = p.SelectedRecipe?.DisplayName.ToString(),
                    });
                }
                foreach (var r in cat.Recipes)
                    recipes.Add(new { id = r.LocalId, name = r.DisplayName.ToString(), icon = "i:" + r.Product.Item.Id, category = cat.Data.DisplayName.ToString() });
            }
        }
        catch (Exception e) { Skills.Log?.Invoke("farm info: " + e.Message); }
        return new { plots, recipes, compost = c.CompostItems.Select(i => new { id = i.Id, name = i.DisplayName.ToString(), icon = "i:" + i.Id }).ToList() };
    }

    public static (bool, string) Do(Game g, string action, string plotId, string recipeId)
    {
        var c = Comp(g); if (c == null) return (false, "No farming here.");
        var plots = c.ActivePlots.Values.Where(p => p.IsPurchased && (plotId == "" || plotId == "all" || p.Plot.LocalId == plotId)).ToList();
        if (plots.Count == 0) return (false, "No such plot.");
        int n = 0;
        foreach (var p in plots)
        {
            switch (action)
            {
                case "harvest": if (p.CanHarvest) { p.Harvest(); n++; } break;
                case "water": if (p.CanWater) { p.Water(); n++; } break;
                case "compost": if (p.CanCompost) { p.Compost(); n++; } break;
                case "plant":
                    if (p.CanPlant)
                    {
                        var rec = c.ActiveCategories.Values.SelectMany(x => x.Recipes).FirstOrDefault(r => r.LocalId == recipeId);
                        if (rec != null) { p.SelectRecipe(rec); if (p.CanPlantSelectedRecipe()) { p.Plant(); n++; } }
                    }
                    break;
                case "buy": if (p.State.CanPurchase) { p.Purchase(); n++; } break;
            }
        }
        return n > 0 ? (true, $"{action}: {n} plot{(n == 1 ? "" : "s")}") : (false, "Nothing to " + action + " (needs level, items or gold?).");
    }
}
