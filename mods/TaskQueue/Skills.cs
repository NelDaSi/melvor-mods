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
    /// <summary>Usable right now: the game's requirements are met and it is a normal (not quest-only) target.</summary>
    public bool Unlocked { get; init; } = true;
    public string Key => $"{Skill}/{Id}";
}

/// <summary>Enumerates targets from the live Game. Add a skill here to make it available in the queue.</summary>
internal static class Skills
{
    public static readonly string[] Names = { "Woodcutting", "Mining", "Fishing" };

    public static Action<string>? Log;

    /// <summary>How many of an item (by full id) the player owns in the bank; -1 if the item id is unknown.</summary>
    public static int CountItem(Game g, string itemId)
    {
        if (!g.Data.TryGetObject<Item>(itemId, out var item) || item == null) return -1;
        var bank = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
        return bank.Inventory.GetQuantity(item);
    }

    private static List<(string Id, string Name)>? _items;
    /// <summary>All items in the game (id, display name), sorted by name. Cached per Game load.</summary>
    public static List<(string Id, string Name)> AllItems(Game g) =>
        _items ??= g.Data.GetDataRegistryOutput<Item>().GetAllObjects().Select(i => (i.Id, i.DisplayName.ToString())).Where(t => t.Item2 != "").OrderBy(t => t.Item2, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Select a target on a skill's action component and make sure it is running. Selecting while already running just switches target.</summary>
    private static bool StartAction(GamesByMalcs.Melvor2.Components.Actions.ActionComponent action, Action select)
    {
        bool before = action.IsStarted;
        select();
        bool mid = action.IsStarted;
        bool ok = mid || action.TryStart();
        Log?.Invoke($"start {action.GetType().Name}: started before={before} after-select={mid} final={action.IsStarted} ok={ok}");
        return ok || action.IsStarted;
    }

    public static List<SkillTarget> All(Game g)
    {
        var list = new List<SkillTarget>();
        var ents = g.Entities.GetAllObjects().ToList();

        var wc = ents.OfType<WoodcuttingEntity>().FirstOrDefault();
        if (wc != null)
            foreach (var tree in wc.Action.Trees.Values)
            {
                var t = tree;
                list.Add(new SkillTarget
                {
                    Skill = "Woodcutting", Id = t.Recipe.LocalId, Name = t.Recipe.DisplayName.ToString(), Product = t.Recipe.Product.Item,
                    Level = () => wc.Experience.Level, Count = i => wc.Action.Inventory.GetQuantity(i),
                    Start = () => StartAction(wc.Action, () => wc.Action.SelectTree(t)),
                    IsRunning = () => wc.Action.IsStarted, Stop = () => wc.Action.TryStop(true), Unlocked = t.Recipe.Requirements.AreMet && t.Recipe.ShowInMilestones,
                });
            }

        var mn = ents.OfType<MiningEntity>().FirstOrDefault();
        if (mn != null)
            foreach (var rock in mn.Action.Rocks.Values)
            {
                var r = rock;
                list.Add(new SkillTarget
                {
                    Skill = "Mining", Id = r.Recipe.LocalId, Name = r.Recipe.DisplayName.ToString(), Product = r.Recipe.Product.Item,
                    Level = () => mn.Experience.Level, Count = i => mn.Action.Inventory.GetQuantity(i),
                    Start = () => StartAction(mn.Action, () => mn.Action.SelectRock(r)),
                    IsRunning = () => mn.Action.IsStarted, Stop = () => mn.Action.TryStop(true), Unlocked = r.Recipe.Requirements.AreMet && r.Recipe.ShowInMilestones,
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
                    Start = () => StartAction(fs.Action, () => { fs.Action.SetCurrentLocation(active.ActiveLocation); fs.Action.SelectRecipe(active); }),
                    IsRunning = () => fs.Action.IsStarted, Stop = () => fs.Action.TryStop(true), Unlocked = kv.Key.Requirements.AreMet && kv.Key.ShowInMilestones,
                });
            }
        return list;
    }
}
