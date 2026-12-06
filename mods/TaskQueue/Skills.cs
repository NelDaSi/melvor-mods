using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Woodcutting;

namespace TaskQueue;

/// <summary>One thing the queue can ask the game to do (a tree, a rock, a fishing spot…), with the hooks the runner needs.</summary>
internal sealed class SkillTarget
{
    public required string Skill { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Main item this target yields, if there is one that item-count rules can watch.</summary>
    public Item? Product { get; init; }
    public required Func<int> Level { get; init; }
    public required Func<Item, int> Count { get; init; }
    /// <summary>Select this target and start the action. False if the game refused (e.g. level too low).</summary>
    public required Func<bool> Start { get; init; }
    public required Func<bool> IsRunning { get; init; }
    public required Action Stop { get; init; }
    public string Key => $"{Skill}/{Id}";
}

/// <summary>Enumerates targets from the live Game. Add a skill here to make it available in the queue.</summary>
internal static class Skills
{
    public static readonly string[] Names = { "Woodcutting", "Mining", "Fishing" };

    public static List<SkillTarget> All(Game g)
    {
        var list = new List<SkillTarget>();
        var ents = g.Entities.GetAllObjects().ToList();

        var wc = ents.OfType<WoodcuttingEntity>().FirstOrDefault();
        if (wc != null)
            foreach (var tree in wc.Action.Trees.Values.Where(t => !t.IsHidden))
            {
                var t = tree;
                list.Add(new SkillTarget
                {
                    Skill = "Woodcutting", Id = t.Recipe.LocalId, Name = t.Recipe.DisplayName.ToString(), Product = t.Recipe.Product.Item,
                    Level = () => wc.Experience.Level, Count = i => wc.Action.Inventory.GetQuantity(i),
                    Start = () => { wc.Action.SelectTree(t); return wc.Action.TryStart(); },
                    IsRunning = () => wc.Action.IsStarted, Stop = () => wc.Action.TryStop(true),
                });
            }

        var mn = ents.OfType<MiningEntity>().FirstOrDefault();
        if (mn != null)
            foreach (var rock in mn.Action.Rocks.Values.Where(r => !r.IsHidden))
            {
                var r = rock;
                list.Add(new SkillTarget
                {
                    Skill = "Mining", Id = r.Recipe.LocalId, Name = r.Recipe.DisplayName.ToString(), Product = r.Recipe.Product.Item,
                    Level = () => mn.Experience.Level, Count = i => mn.Action.Inventory.GetQuantity(i),
                    Start = () => { mn.Action.SelectRock(r); return mn.Action.TryStart(); },
                    IsRunning = () => mn.Action.IsStarted, Stop = () => mn.Action.TryStop(true),
                });
            }

        var fs = ents.OfType<FishingEntity>().FirstOrDefault();
        if (fs != null)
            foreach (var kv in fs.Action.Recipes)
            {
                var active = kv.Value;
                list.Add(new SkillTarget
                {
                    Skill = "Fishing", Id = kv.Key.LocalId, Name = $"{kv.Key.DisplayName} ({kv.Key.Location.DisplayName})",
                    Level = () => fs.Experience.Level, Count = i => fs.Action.Inventory.GetQuantity(i),
                    Start = () => { fs.Action.SetCurrentLocation(active.ActiveLocation); fs.Action.SelectRecipe(active); return fs.Action.TryStart(); },
                    IsRunning = () => fs.Action.IsStarted, Stop = () => fs.Action.TryStop(true),
                });
            }
        return list;
    }
}
