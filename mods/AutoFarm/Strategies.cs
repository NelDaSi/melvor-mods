using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Farming;

namespace AutoFarm;

/// <summary>Orders a category's recipes by what a plot wants. The caller tries them in turn until one can be planted.</summary>
internal static class Strategies
{
    public static readonly (Strategy S, string Label, string Hint)[] All =
    {
        (Strategy.Default, "Same as default", "Follows the default choice at the top."),
        (Strategy.Fixed, "A seed I pick", "Always plants the seed you choose for this plot."),
        (Strategy.Value, "Highest sell value", "The crop whose harvest sells for the most (price x amount)."),
        (Strategy.ValuePerHour, "Best value per hour", "Sell value divided by growing time: best when you replant often."),
        (Strategy.LowestStock, "Least in my bank", "The crop you own the least of: keeps a spread of everything."),
        (Strategy.Xp, "Most XP", "The crop that gives the most farming XP per harvest."),
        (Strategy.Fastest, "Fastest to grow", "The crop that is ready soonest."),
        (Strategy.Off, "Do not replant", "Harvests and leaves the plot empty."),
    };

    public static string Label(Strategy s) => All.First(a => a.S == s).Label;

    public static IEnumerable<FarmingRecipe> Order(List<FarmingRecipe> recipes, Strategy s, string fixedId, BankEntity bank)
    {
        switch (s)
        {
            case Strategy.Fixed: return recipes.Where(r => r.LocalId == fixedId);
            case Strategy.Value: return recipes.OrderByDescending(r => HarvestValue(r, bank));
            case Strategy.ValuePerHour: return recipes.OrderByDescending(r => HarvestValue(r, bank) / Math.Max(1.0, Num(Safe(() => r.BaseInterval))));
            case Strategy.LowestStock: return recipes.OrderBy(r => Stock(r, bank)).ThenByDescending(r => HarvestValue(r, bank));
            case Strategy.Xp: return recipes.OrderByDescending(r => Num(Safe(() => r.BaseExperience)));
            case Strategy.Fastest: return recipes.OrderBy(r => Num(Safe(() => r.BaseInterval)));
            default: return Enumerable.Empty<FarmingRecipe>();
        }
    }

    public static double HarvestValue(FarmingRecipe r, BankEntity bank)
    {
        // the sale price is a stat node, not a number: read its Value
        try { var item = r.Product.Item; return Num(bank.ItemSales.GetItemStats(item).PricePerItem.Value) * Math.Max(1, r.Product.Quantity); }
        catch { return 0; }
    }

    public static int Stock(FarmingRecipe r, BankEntity bank) { try { return bank.Inventory.GetQuantity(r.Product.Item); } catch { return 0; } }

    private static object? Safe(Func<object?> f) { try { return f(); } catch { return null; } }

    /// <summary>The game uses several number types (ints, doubles, TimeSpan, its own wrappers): turn any of them into a double.</summary>
    public static double Num(object? o) => o switch
    {
        null => 0,
        TimeSpan t => t.TotalMilliseconds,
        IConvertible c => Convert.ToDouble(c),
        _ => double.TryParse(o.ToString(), out var d) ? d : 0,
    };
}
