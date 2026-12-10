using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Data.Items;

namespace AutoInventory;

/// <summary>One kind of item. <see cref="Tab"/> is the tab it gets; if you already have a tab named like one of <see cref="Aliases"/> (or the tab name), that tab is used instead of making a new one.</summary>
internal sealed record Category(string Id, string Tab, string Hint, params string[] Aliases);

/// <summary>Decides which category an item belongs to, from what the game says about it: its capabilities (worn, eaten, opened, buried, belt, trap...) and its bank tags (which skills make or use it), plus its name.</summary>
internal static class Classifier
{
    public static readonly Category[] All =
    {
        new("weapons",    "Weapons",       "Swords, bows, staves, wands and other weapons.", "Weapon"),
        new("ammo",       "Ammo",          "Arrows, bolts and other ammunition.", "Ammunition", "Arrows"),
        new("armour",     "Armour",        "Armour, jewellery and everything else you wear.", "Armor", "Equipment", "Gear", "Armour & Gear"),
        new("tools",      "Tools",         "Toolbelt items: skill gloves, boots, belts and keys.", "Toolbelt", "Belt"),
        new("food",       "Food",          "Food you can eat, the raw fish and meat that become it, and cooking goods.", "Cooking"),
        new("farming",    "Farming",       "Seeds, compost and what the farm grows.", "Seeds", "Farm", "Crops"),
        new("herblore",   "Herblore",      "Herbs, potions and other Herblore goods.", "Potions", "Herbs"),
        new("runes",      "Runes",         "Runes and rune essence.", "Magic"),
        new("bones",      "Bones",         "Bones and other things you bury.", "Prayer"),
        new("containers", "Containers",    "Nests, boxes, chests and other things you open.", "Chests", "Openables"),
        new("traps",      "Traps & Bait",  "Hunting traps and fishing bait.", "Hunting", "Bait", "Traps"),
        new("raw",        "Raw Material",  "Logs, ores, stone and other gathered materials.", "Raw Materials", "Resources", "Materials"),
        new("crafting",   "Crafting",      "Bars, shafts, bowstrings and other things made to craft with.", "Smithing", "Components"),
        new("loot",       "Loot",          "Monster drops, trophies and other loot.", "Drops", "Trophies", "Misc"),
    };

    public static Category Get(string id) => All.First(c => c.Id == id);

    private static bool Has(Item i, string skill, bool? product = null, bool? ingredient = null)
        => i.BankTags.Any(t => t.BankTag.DisplayName.ToString() == skill && (product == null || t.IsProduct == product) && (ingredient == null || t.IsIngredient == ingredient));

    private static bool Cap(Item i, string name) => i.Capabilities.Any(c => c.GetType().Name == name);

    private static bool IsAmmo(Item i) => i.Capabilities.TryGet<EquipmentCapability>(out var e) && e.AmmoType != null;

    /// <summary>The category id for the item, or null if none fits (it then stays where it is).</summary>
    public static string? Of(Item i)
    {
        var name = i.DisplayName.ToString();
        if (Cap(i, "WeaponCapability")) return "weapons";
        if (Cap(i, "EquipmentCapability")) return IsAmmo(i) ? "ammo" : "armour";
        if (Cap(i, "ToolbeltCapability")) return name.Contains("Potion", StringComparison.Ordinal) ? "herblore" : "tools";
        if (Cap(i, "FoodCapability")) return "food";
        if (Cap(i, "BuryCapability")) return "bones";
        if (Cap(i, "OpenableCapability")) return "containers";
        if (Cap(i, "HuntingTrapCapability") || Cap(i, "FishingBaitCapability")) return "traps";
        if (Cap(i, "CompostCapability") || name.EndsWith(" Seed", StringComparison.Ordinal)) return "farming";
        if (name.StartsWith("Raw ", StringComparison.Ordinal) && Has(i, "Cooking", ingredient: true)) return "food";
        if (name.Contains("Rune", StringComparison.Ordinal) || Has(i, "Runecrafting", product: true)) return "runes";
        if (Has(i, "Cooking", product: true)) return "food";
        if (Has(i, "Woodcutting", product: true) || Has(i, "Mining", product: true) || Has(i, "Fishing", product: true) || Has(i, "Firemaking", product: true)) return "raw";
        if (Has(i, "Farming", product: true)) return "farming";
        if (Has(i, "Herblore", product: true) || name.Contains("Herb", StringComparison.Ordinal)) return "herblore";
        if (Has(i, "Smithing") || Has(i, "Fletching") || Has(i, "Crafting")) return "crafting";
        if (name.EndsWith("(c)", StringComparison.Ordinal) || Has(i, "Combat", product: true) || Has(i, "Hunting", product: true) || Has(i, "Thieving", product: true)) return "loot";
        return null;
    }
}
