using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Components.Characters;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Thieving;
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
    /// <summary>The game has this exact recipe/enemy selected (several targets of one skill share IsRunning). Null = unknown.</summary>
    public Func<bool>? IsSelected { get; init; }
    /// <summary>Uses up ingredients, so the game stops the action by itself when they run out.</summary>
    public bool Consumes { get; init; }
    /// <summary>A fighting target: offers the "kill N" rule, and has no skill level to watch.</summary>
    public bool IsCombat { get; init; }
    /// <summary>For the phone page: the area a fight belongs to, a short name and a detail line ("Lv 12").</summary>
    public string Group { get; init; } = "";
    public string Short { get; init; } = "";
    public string Detail { get; init; } = "";
    /// <summary>An instant step (sell, equip, switch loadout): done in one go when its turn comes, nothing keeps running.</summary>
    public Func<QueueEntry, (bool Ok, string Note)>? Instant { get; init; }
    /// <summary>The entry needs a picked item (sell / equip).</summary>
    public bool NeedsItem { get; init; }
    /// <summary>What one craft uses up and how many of the main product it makes (crafting-style targets only).</summary>
    public Func<List<(Item Item, int Qty)>>? Ingredients { get; init; }
    public int ProductQty { get; init; } = 1;
    /// <summary>An item this target is a source of even though it is not the main product (a fishing spot's catch). Used by plan-an-item only.</summary>
    public Func<IEnumerable<Item>>? Provides { get; init; }
    /// <summary>Astrology: this constellation's knowledge and how many minor nodes that knowledge has made available.</summary>
    public Func<double>? Knowledge { get; init; }
    public Func<int>? Nodes { get; init; }
    public string Key => $"{Skill}/{Id}";
}

/// <summary>Enumerates targets from the live Game. Add a skill here to make it available in the queue.</summary>
internal static partial class Skills
{
    public static readonly string[] Names = { "Woodcutting", "Mining", "Fishing", "Firemaking", "Cooking", "Smithing", "Crafting", "Fletching", "Runecrafting", "Herblore", "Thieving", "Astrology", "Combat", "Wait", "Sell", "Equip" };

    public static Action<string>? Log;

    /// <summary>How many of an item (by full id) the player owns in the bank; -1 if the item id is unknown.</summary>
    public static int CountItem(Game g, string itemId)
    {
        if (!g.Data.TryGetObject<Item>(itemId, out var item) || item == null) return -1;
        var bank = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
        return bank.Inventory.GetQuantity(item);
    }

    /// <summary>Player hitpoints as 0-100, or null when there is no combat entity.</summary>
    public static double? PlayerHpPercent(Game g)
    {
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); if (cb == null) return null;
        var h = cb.Player.Health; return h.Max <= 0 ? null : 100.0 * h.Current / h.Max;
    }

    /// <summary>How many of the selected combat food the player owns; -1 when none is selected.</summary>
    public static int FoodCount(Game g)
    {
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); var f = cb?.Food.SelectedFood;
        return f == null ? -1 : cb!.Food.Inventory.GetQuantity(f.Item);
    }

    private static GamesByMalcs.Melvor2.Entities.Bank.BankEntity Bank(Game g) => g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();

    /// <summary>Free slots left in the bank (every kind of item takes one slot).</summary>
    public static int BankFreeSlots(Game g) { var inv = Bank(g).Inventory; return inv.MaxStacks - inv.StackCount; }

    /// <summary>Gold pieces the player has; -1 when the currency cannot be found.</summary>
    public static long Gold(Game g)
    {
        var cur = g.Data.GetDataRegistryOutput<GamesByMalcs.Melvor2.Data.Currencies.Currency>().GetAllObjects().OrderBy(c => c.DisplayPriority).FirstOrDefault(c => c.DisplayName.ToString().Contains("Gold", StringComparison.OrdinalIgnoreCase))
                  ?? g.Data.GetDataRegistryOutput<GamesByMalcs.Melvor2.Data.Currencies.Currency>().GetAllObjects().OrderBy(c => c.DisplayPriority).FirstOrDefault();
        return cur == null ? -1 : Bank(g).Wallet.GetQuantity(cur);
    }

    /// <summary>Prayer points the player has; -1 when there is no combat entity.</summary>
    public static long PrayerPoints(Game g)
    {
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); if (cb == null) return -1;
        return cb.Prayer.Wallet.Stacks.Values.Sum(s => s.Quantity);
    }

    /// <summary>How many shots or spell casts the player has left with the weapon in hand; -1 when the weapon needs neither.</summary>
    public static int AmmoLeft(Game g)
    {
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); if (cb == null) return -1;
        var weapon = cb.Equipment.CurrentWeapon.Weapon;
        if (cb.Player.GetSelectedStance(weapon.Type).CombatStyle.UsesSpells)
        {
            var spell = cb.MagicSpells.SelectedSpell; if (spell == null) return -1;
            var costs = spell.RuneStats.RuneCosts.Values.Where(v => v.Value.Quantity > 0).Select(v => cb.MagicSpells.Inventory.GetQuantity(v.Value.Item) / v.Value.Quantity).ToList();
            return costs.Count == 0 ? -1 : costs.Min();
        }
        var ammo = weapon.RequiredAmmoType; if (ammo == null) return -1;
        int n = 0;
        foreach (var it in cb.Equipment.EquippedItems)
            if (it.Capabilities.TryGet<GamesByMalcs.Melvor2.Components.Equipment.EquipmentCapability>(out var cap) && cap.AmmoType == ammo) n += cb.Equipment.GetEquippedQuantity(it);
        return n;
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

    /// <summary>Adds one target per recipe of a crafting-style skill (cooking, firemaking, smithing…). Product selects the item item-count rules watch.</summary>
    private static void AddCrafting<TR, TA>(List<SkillTarget> list, string skill, CraftingActionComponent<TR, TA> comp, Func<int> level, Func<TA, TR> recipeOf, Func<TR, ItemQuantity?> product, Func<TR, bool> unlocked, Func<TR, GamesByMalcs.Melvor2.Data.Recipes.RecipeIngredients?> ingredients)
        where TR : class, ICraftingRecipe, GamesByMalcs.Melvor2.Data.INamespacedDataClass<TR> where TA : class, IActiveCraftingRecipe
    {
        foreach (var kv in comp.ActiveRecipes)
        {
            var active = kv.Value; var rec = kv.Key;
            list.Add(new SkillTarget
            {
                Skill = skill, Id = rec.LocalId, Name = rec.DisplayName.ToString(), Product = product(rec)?.Item,
                Level = level, Count = i => comp.Inventory.GetQuantity(i),
                Start = () => StartAction(comp, () => comp.SelectRecipe(active)),
                IsRunning = () => comp.IsStarted, Stop = () => comp.TryStop(true), Unlocked = unlocked(rec), Consumes = true,
                IsSelected = () => ReferenceEquals(comp.CreatingRecipe ?? comp.SelectedRecipe, active),
                Ingredients = () => ingredients(rec)?.Items.Select(q => (q.Item, q.Quantity)).ToList() ?? new(),
                ProductQty = Math.Max(1, product(rec)?.Quantity ?? 1),
            });
        }
    }

    private static Item? FirstItem(System.Collections.Generic.IEnumerable<ItemQuantity> q) => q.FirstOrDefault()?.Item;

    // ---- combat kill counter: one subscription to the player's enemy-killed event, removed on mod shutdown
    public static int KillCount;
    /// <summary>Times the player died since the mod loaded (one subscription, like the kill counter).</summary>
    /// <summary>The loadouts of the character: (LocalId, name, unlocked).</summary>
    public static List<(string Id, string Name)> Loadouts(Game g)
    {
        var cbe = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();
        return cbe == null ? new() : cbe.Loadouts.ActiveLoadouts.Values.Where(l => l.IsUnlocked).Select(l => (l.Data.LocalId.ToString(), l.Name.ToString())).ToList();
    }
    public static (bool Ok, string Note) SwapLoadout(Game g, string localId)
    {
        var cbe = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();
        var slot = cbe?.Loadouts.ActiveLoadouts.Values.FirstOrDefault(l => l.Data.LocalId.ToString() == localId);
        if (cbe == null || slot == null) return (false, "loadout not found");
        if (!slot.IsUnlocked) return (false, "loadout is locked");
        cbe.Loadouts.SwapToLoadout(slot.Data); return (true, "");
    }
    public static int DeathCount;
    private static CharacterComponent? _deathSource;
    private static EventHandler<EventArgs>? _deathHandler;
    private static EnemyComponent? _killSource;
    private static EventHandler<EnemyKilledEventArgs>? _killHandler;
    private static void HookKills(CombatEntity ce)
    {
        if (ReferenceEquals(_killSource, ce.Enemy)) return;
        UnhookKills();
        _killHandler = (_, _) => KillCount++;
        _killSource = ce.Enemy; ce.Enemy.Killed += _killHandler;
        _deathHandler = (_, _) => DeathCount++;
        _deathSource = ce.Player; ce.Player.Died += _deathHandler;
    }
    public static void UnhookKills()
    {
        if (_killSource != null && _killHandler != null) _killSource.Killed -= _killHandler;
        _killSource = null; _killHandler = null;
        if (_deathSource != null && _deathHandler != null) _deathSource.Died -= _deathHandler;
        _deathSource = null; _deathHandler = null;
    }

    /// <summary>Live combat facts for the phone: my HP, the enemy and its HP, the selected food. Null without a combat entity.</summary>
    public static object? CombatInfo(Game g)
    {
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); if (cb == null) return null;
        var me = cb.Player.Health; var food = cb.Food.SelectedFood;
        object? enemy = null;
        try { var e = cb.Enemy; if (cb.Action.IsStarted && e.Enemy != null) enemy = new { icon = "e:" + (cb.Areas.CurrentArea?.Area?.LocalId ?? "") + "/" + e.Enemy.LocalId, name = e.Enemy.DisplayName.ToString(), hp = e.Health.Current, hpMax = e.Health.Max }; } catch (Exception ex) { Diag.Swallowed("Skills.CombatEnemy", ex); }
        return new { name = cb.CharacterName, hp = me.Current, hpMax = me.Max, enemy, food = food == null ? null : new { icon = "i:" + food.Item.Id, name = food.Item.DisplayName.ToString(), count = cb.Food.Inventory.GetQuantity(food.Item) } };
    }
    public static void EatOnce(Game g) { var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); cb?.Food.ManualEat(); }

    /// <summary>Why the player cannot attack right now ("out of ammo", "out of runes", "no spell picked"), or "" when it can. The game would otherwise keep the fight going while the monster hits.</summary>
    public static string CannotAttack(Game g)
    {
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault(); if (cb == null) return "";
        var weapon = cb.Equipment.CurrentWeapon.Weapon;
        var ammo = weapon.RequiredAmmoType;
        if (ammo != null && !cb.Equipment.IsAmmoEquipped(ammo)) return "out of ammo";
        if (cb.Player.GetSelectedStance(weapon.Type).CombatStyle.UsesSpells)
        {
            var spell = cb.MagicSpells.SelectedSpell; if (spell == null) return "no spell picked";
            if (spell.RuneStats.RuneCosts.Values.Any(v => cb.MagicSpells.Inventory.GetQuantity(v.Value.Item) < v.Value.Quantity)) return "out of runes";
        }
        return "";
    }

    private static SkillTarget InstantTarget(string skill, string id, string name, bool needsItem, Func<QueueEntry, (bool, string)> run) => new()
    {
        Skill = skill, Id = id, Name = name, NeedsItem = needsItem, Instant = run,
        Level = () => 0, Count = _ => 0, Start = () => false, IsRunning = () => false, Stop = () => { },
    };

    private static (bool, string) SellItem(Game g, QueueEntry e)
    {
        var bank = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
        if (!g.Data.TryGetObject<Item>(e.ItemId, out var item) || item == null) return (false, "unknown item");
        int n = bank.Inventory.GetQuantity(item) - Math.Max(0, e.Value);
        if (n <= 0) return (true, "nothing to sell");
        bank.ItemSales.SellItem(item, bank.ItemSales.GetItemStats(item), n);
        return (true, $"sold {n:N0} {item.DisplayName}");
    }

    private static (bool, string) EquipItem(Game g, QueueEntry e)
    {
        var bank = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().First();
        if (!g.Data.TryGetObject<Item>(e.ItemId, out var item) || item == null) return (false, "unknown item");
        int have = bank.Inventory.GetQuantity(item);
        if (have <= 0) return (cb.Equipment.IsItemEquipped(item), cb.Equipment.IsItemEquipped(item) ? "already worn" : "none in the bank");
        var slots = cb.Equipment.GetAvailableSlotsForItem(item);
        if (slots.Count == 0) return (false, "cannot be worn (requirements or no slot)");
        int before = bank.Inventory.GetQuantity(item);
        bank.ItemEquipping.EquipItem(item, have, slots[0].Slot.Slot);
        bool moved = bank.Inventory.GetQuantity(item) < before || cb.Equipment.IsItemEquipped(item);
        return (moved, moved ? $"equipped {item.DisplayName}" : "the game did not equip it");
    }

    private static (bool, string) UnequipItem(Game g, QueueEntry e)
    {
        var cb = g.Entities.GetAllObjects().OfType<CombatEntity>().First();
        if (!g.Data.TryGetObject<Item>(e.ItemId, out var item) || item == null) return (false, "unknown item");
        if (!cb.Equipment.IsItemEquipped(item)) return (true, "not worn");
        return cb.Equipment.TryUnequipItem(item) ? (true, $"took off {item.DisplayName}") : (false, "the game would not take it off (bank full?)");
    }

    private static IEnumerable<GamesByMalcs.Melvor2.Components.ToolbeltEquipping.ToolbeltEquippingComponent> BeltComponents(Game g) =>
        g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First().ToolbeltComponents.RegisteredComponents;

    private static (bool, string) EquipBelt(Game g, QueueEntry e)
    {
        var bank = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
        if (!g.Data.TryGetObject<Item>(e.ItemId, out var item) || item == null) return (false, "unknown item");
        var comps = BeltComponents(g).Where(c => c.Toolbelt.GetAvailableSlotsForItem(item).Count > 0 || c.Toolbelt.IsItemEquipped(item)).ToList();
        if (comps.Count == 0) return (false, "not a toolbelt item you can use (or no free slot)");
        int have = bank.Inventory.GetQuantity(item);
        if (comps.Any(c => c.Toolbelt.IsItemEquipped(item)) && have <= 0) return (true, "already on the toolbelt");
        if (have <= 0) return (false, "none in the bank");
        var comp = comps.First(c => c.Toolbelt.GetAvailableSlotsForItem(item).Count > 0);
        var slot = comp.Toolbelt.GetAvailableSlotsForItem(item)[0].Slot;
        int qty = item.Capabilities.TryGet<GamesByMalcs.Melvor2.Components.Toolbelt.ToolbeltCapability>(out var cap) && cap.CanEquipQuantity ? have : 1;
        comp.EquipItem(item, qty, slot);
        bool ok = comp.Toolbelt.IsItemEquipped(item);
        return (ok, ok ? $"put {item.DisplayName} on the toolbelt" : "the game did not equip it");
    }

    private static (bool, string) UnequipBelt(Game g, QueueEntry e)
    {
        if (!g.Data.TryGetObject<Item>(e.ItemId, out var item) || item == null) return (false, "unknown item");
        foreach (var comp in BeltComponents(g))
            foreach (var slot in comp.Toolbelt.Config.ToolbeltSlots)
                if (comp.Toolbelt.TryGetActiveSlot(slot, out var active) && active.Equipped?.Item == item)
                {
                    comp.UnequipSlot(slot);   // the equipping component hands the item back to the bank (the belt's own TryUnequipItem does not)
                    return comp.Toolbelt.IsItemEquipped(item) ? (false, "the game would not take it off (bank full?)") : (true, $"took {item.DisplayName} off the toolbelt");
                }
        return (true, "not on the toolbelt");
    }

    private static (bool, string) PickFood(Game g, GamesByMalcs.Melvor2.Components.CombatFood.FoodComponent food, QueueEntry e)
    {
        if (!g.Data.TryGetObject<Item>(e.ItemId, out var item) || item == null) return (false, "unknown item");
        if (food.SelectedFood?.Item == item) return (true, "already selected");
        if (CountItem(g, e.ItemId) <= 0) return (false, "none of it in the bank");
        food.SelectFood(item);
        return food.SelectedFood?.Item == item ? (true, $"food is now {item.DisplayName}") : (false, "that is not food this skill can eat");
    }

    private static (bool, string) PickBait(Game g, FishingEntity fe, QueueEntry e)
    {
        if (!g.Data.TryGetObject<Item>(e.ItemId, out var item) || item == null) return (false, "unknown item");
        if (fe.BaitComponent.SelectedBait == item) return (true, "already selected");
        if (!fe.BaitComponent.BaitItems.Contains(item)) return (false, "not a fishing bait");
        if (CountItem(g, e.ItemId) <= 0) return (false, "none of it in the bank");
        fe.BaitComponent.SelectBait(item);
        return fe.BaitComponent.SelectedBait == item ? (true, $"bait is now {item.DisplayName}") : (false, "the game did not select it");
    }

    public static List<SkillTarget> All(Game g)
    {
        var list = new List<SkillTarget>();
        var ents = g.Entities.GetAllObjects().ToList();
        list.Add(InstantTarget("Sell", "sell", "Sell picked item (value = keep this many)", true, e => SellItem(g, e)));
        list.Add(InstantTarget("Equip", "equip", "Equip picked item", true, e => EquipItem(g, e)));
        list.Add(InstantTarget("Equip", "unequip", "Take off picked item", true, e => UnequipItem(g, e)));
        list.Add(InstantTarget("Equip", "belt", "Toolbelt: equip picked item", true, e => EquipBelt(g, e)));
        list.Add(InstantTarget("Equip", "unbelt", "Toolbelt: take off picked item", true, e => UnequipBelt(g, e)));
        foreach (var fe in ents.OfType<GamesByMalcs.Melvor2.Components.CombatFood.IFoodEntity>())
        {
            var food = fe.Food; var nm = fe.GetType().Name.Replace("Entity", "");
            list.Add(InstantTarget("Equip", "food/" + nm, $"Food for {nm}: picked item", true, e => PickFood(g, food, e)));
        }
        var fish = ents.OfType<FishingEntity>().FirstOrDefault();
        if (fish != null) list.Add(InstantTarget("Equip", "bait", "Fishing bait: picked item", true, e => PickBait(g, fish, e)));
        var cbe = ents.OfType<CombatEntity>().FirstOrDefault();
        if (cbe != null)
            foreach (var ls in cbe.Loadouts.ActiveLoadouts.Values)
            {
                var slot = ls;
                list.Add(InstantTarget("Equip", "loadout/" + slot.Data.LocalId, "Loadout: " + slot.Name, false, _ =>
                {
                    if (!slot.IsUnlocked) return (false, "loadout is locked");
                    cbe.Loadouts.SwapToLoadout(slot.Data); return (true, "switched loadout");
                }));
            }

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
                    IsSelected = () => ReferenceEquals(wc.Action.CuttingTree, t),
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
                    IsSelected = () => ReferenceEquals(mn.Action.CurrentRock, r),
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
                    Provides = () => kv.Key.RandomProducts.Items.Select(x => x.Item).ToList(),
                    Level = () => fs.Experience.Level, Count = i => fs.Action.Inventory.GetQuantity(i),
                    Start = () => StartAction(fs.Action, () => { fs.Action.SetCurrentLocation(active.ActiveLocation); fs.Action.SelectRecipe(active); }),
                    IsRunning = () => fs.Action.IsStarted, Stop = () => fs.Action.TryStop(true), Unlocked = kv.Key.Requirements.AreMet && kv.Key.ShowInMilestones,
                    IsSelected = () => ReferenceEquals(fs.Action.CurrentRecipe, active),
                });
            }

        var fm = ents.OfType<FiremakingEntity>().FirstOrDefault();
        if (fm != null)
            AddCrafting(list, "Firemaking", fm.Action, () => fm.Experience.Level, a => a.Recipe, r => r.Products.FirstOrDefault(), r => r.Requirements.AreMet && r.ShowInMilestones, r => r.Ingredients);

        var ck = ents.OfType<CookingEntity>().FirstOrDefault();
        if (ck != null)
            AddCrafting(list, "Cooking", ck.Action, () => ck.Experience.Level, a => a.Recipe, r => r.Products.FirstOrDefault(), r => r.Requirements.AreMet && r.ShowInMilestones, r => r.Ingredients);

        var hb = ents.OfType<HerbloreEntity>().FirstOrDefault();
        if (hb != null)
            AddCrafting(list, "Herblore", hb.Action, () => hb.Experience.Level, a => a.Recipe, r => r.Products.FirstOrDefault(), r => r.Requirements.AreMet && r.ShowInMilestones, r => r.Ingredients);

        var th = ents.OfType<ThievingEntity>().FirstOrDefault();
        if (th != null)
            foreach (var kv in th.Action.ActiveRecipes)
            {
                var active = kv.Value; var rec = kv.Key;
                list.Add(new SkillTarget
                {
                    Skill = "Thieving", Id = rec.LocalId, Name = $"{rec.DisplayName} ({rec.Category.DisplayName})",
                    Level = () => th.Experience.Level, Count = i => th.Action.Inventory.GetQuantity(i),
                    Start = () => StartAction(th.Action, () =>
                    {
                        if (th.Action.ActiveLocations.TryGetValue(rec.Category, out var loc)) th.Action.SelectCategory(loc);
                        th.Action.SelectRecipe(active);
                        if (!th.Action.IsStarted) th.Action.TryStartActiveRecipe(active);
                    }),
                    IsRunning = () => th.Action.IsStarted, Stop = () => th.Action.TryStop(true), IsSelected = () => ReferenceEquals(th.Action.CurrentRecipe ?? th.Action.SelectedRecipe, active),
                    Unlocked = th.Action.CanThieveRecipe(active) && rec.ShowInMilestones,
                });
            }

        var astro = ents.OfType<GamesByMalcs.Melvor2.Entities.Astrology.AstrologyEntity>().FirstOrDefault();
        if (astro != null)
            foreach (var kv in astro.Action.ActiveConstellations)
            {
                var active = kv.Value; var con = kv.Key;
                list.Add(new SkillTarget
                {
                    Skill = "Astrology", Id = con.LocalId, Name = con.DisplayName.ToString(),
                    Level = () => astro.Experience.Level, Count = i => astro.Action.Inventory.GetQuantity(i),
                    Start = () => StartAction(astro.Action, () => { astro.Action.SelectedConstellation = active; astro.Action.StudyConstellation(active); }),
                    IsRunning = () => astro.Action.IsStarted && astro.Action.StudiedConstellation == active, Stop = () => astro.Action.TryStop(true),
                    Knowledge = () => active.Knowledge, Nodes = () => active.AvailableMinorNodeCount,
                    Unlocked = GamesByMalcs.Melvor2.Entities.Astrology.AstrologyActionComponent.AreConstellationRequirementsMet(active) && con.ShowInMilestones,
                });
            }

        var cb = ents.OfType<CombatEntity>().FirstOrDefault();
        if (cb != null)
        {
            HookKills(cb);
            foreach (var active in cb.Areas.ActiveAreas.Values)
            {
                bool areaOpen = active.UnlockRequirements.AreMet;
                if (active.Area is CombatArea area)
                    foreach (var enemy in area.Enemies)
                    {
                        var en = enemy;
                        list.Add(new SkillTarget
                        {
                            Skill = "Combat", Id = $"{area.LocalId}/{en.LocalId}", Name = $"{en.DisplayName} ({area.DisplayName})", IsCombat = true, Consumes = true,
                            Group = area.DisplayName.ToString(), Short = en.DisplayName.ToString(), Detail = $"Lv {en.CombatLevel}",
                            Level = () => 0, Count = i => cb.Areas.Inventory.GetQuantity(i),
                            Start = () => StartAction(cb.Action, () => cb.Areas.SelectEnemy(area, en)),
                            IsRunning = () => cb.Action.IsStarted, Stop = () => cb.Action.TryStop(true), Unlocked = areaOpen && en.Requirements.AreMet,
                            IsSelected = () => ReferenceEquals(cb.Areas.CurrentArea?.Area, area) && ReferenceEquals(cb.Areas.SelectedEnemy, en),
                        });
                    }
                else if (active.Area is Dungeon dg)
                    list.Add(new SkillTarget
                    {
                        Skill = "Combat", Id = "dungeon/" + dg.LocalId, Name = $"Dungeon: {dg.DisplayName}", IsCombat = true, Consumes = true,
                        Group = "Dungeons", Short = dg.DisplayName.ToString(), Detail = "",
                        Level = () => 0, Count = i => cb.Areas.Inventory.GetQuantity(i),
                        Start = () => StartAction(cb.Action, () => cb.Areas.SelectDungeon(dg)),
                        IsRunning = () => cb.Action.IsStarted, Stop = () => cb.Action.TryStop(true), Unlocked = areaOpen,
                        IsSelected = () => ReferenceEquals(cb.Areas.CurrentArea?.Area, dg),
                    });
            }
        }

        void Artisan(string skill, ArtisanActionComponent act, Func<int> lvl)
            => AddCrafting(list, skill, act, lvl, a => a.Recipe, r => r.Products.FirstOrDefault(), r => r.Requirements.AreMet && r.ShowInMilestones, r => r.Ingredients);
        var sm = ents.OfType<GamesByMalcs.Melvor2.Entities.Smithing.SmithingEntity>().FirstOrDefault();
        if (sm != null) Artisan("Smithing", sm.Action, () => sm.Experience.Level);
        var cr = ents.OfType<GamesByMalcs.Melvor2.Entities.Crafting.CraftingEntity>().FirstOrDefault();
        if (cr != null) Artisan("Crafting", cr.Action, () => cr.Experience.Level);
        var fl = ents.OfType<GamesByMalcs.Melvor2.Entities.Fletching.FletchingEntity>().FirstOrDefault();
        if (fl != null) Artisan("Fletching", fl.Action, () => fl.Experience.Level);
        var rc = ents.OfType<GamesByMalcs.Melvor2.Entities.Runecrafting.RunecraftingEntity>().FirstOrDefault();
        if (rc != null) Artisan("Runecrafting", rc.Action, () => rc.Experience.Level);
        AddExtras(g, list);
        return list;
    }
}
