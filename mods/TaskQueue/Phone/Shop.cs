using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Shop;
using GamesByMalcs.Melvor2.Entities.Shop;

namespace TaskQueue;

/// <summary>The game's Shop for the phone page: what can be bought, what it costs, what you can afford, and the buy button.</summary>
public static class Shop
{
    private static ShopEntity? Entity(Game g) => g.Entities.GetAllObjects().OfType<ShopEntity>().FirstOrDefault();

    private static string Cost(ShopPurchase p)
    {
        var parts = new List<string>();
        try { foreach (var c in p.Costs.Currencies) parts.Add($"{c.Quantity:N0} {c.Currency.DisplayNameShort}"); } catch { }
        try { foreach (var i in p.Costs.Items) parts.Add($"{i.Quantity:N0} {i.Item.DisplayName}"); } catch { }
        return parts.Count == 0 ? "Free" : string.Join(" + ", parts);
    }

    /// <summary>How many times over the wallet and the bank can pay the cost (the game's own cap ignores what you own).</summary>
    private static int Affordable(ShopComponent sh, ShopPurchase p)
    {
        long n = long.MaxValue;
        try { foreach (var c in p.Costs.Currencies) if (c.Quantity > 0) n = Math.Min(n, sh.Wallet.GetQuantity(c.Currency) / c.Quantity); } catch { return 0; }
        try { foreach (var i in p.Costs.Items) if (i.Quantity > 0) n = Math.Min(n, sh.Inventory.GetQuantity(i.Item) / i.Quantity); } catch { return 0; }
        return n == long.MaxValue ? 1 : (int)Math.Min(n, int.MaxValue);
    }

    private static bool Met(ShopPurchase p) { try { return p.Requirements.AreMet; } catch { return true; } }

    public static object? Info(Game g)
    {
        var e = Entity(g); if (e == null) return null;
        var sh = e.Shop;
        var cats = new List<object>();
        foreach (var cat in e.Config.Categories)
        {
            var list = new List<object>();
            bool catOpen = true; try { catOpen = cat.Requirements.AreMet; } catch { }
            foreach (var p in sh.Purchases.Where(x => x.Category == cat))
            {
                try
                {
                    bool bought = sh.IsPurchased(p); bool met = Met(p);
                    int canBuy = 0; try { canBuy = met && !bought ? Math.Min(Affordable(sh, p), sh.CapPurchaseQuantity(p, 1)) : 0; } catch { }
                    string desc = ""; try { desc = p.Description?.ToString() ?? ""; } catch { }
                    string sub = ""; try { sub = p.Subcategory?.DisplayName.ToString() ?? ""; } catch { }
                    int owned = 0; try { owned = sh.GetUpgradesPurchased(p); } catch { }
                    list.Add(new { id = p.Id, name = p.DisplayName.ToString(), desc, cost = Cost(p), sub, bought, locked = !met, canBuy = canBuy > 0, owned, bulk = p.AllowBulkPurchase, upgrade = p.IsUpgrade });
                }
                catch (Exception ex) { Skills.Log?.Invoke("shop purchase: " + ex.Message); }
            }
            if (list.Count > 0) cats.Add(new { name = cat.DisplayName.ToString(), open = catOpen, purchases = list });
        }
        var gold = new List<object>();
        try { foreach (var s in sh.Wallet.Stacks) gold.Add(new { name = s.Key.DisplayNameShort.ToString(), qty = s.Value.Quantity }); } catch { }
        return new { categories = cats, wallet = gold };
    }

    public static (bool, string) Buy(Game g, string id, int qty)
    {
        var e = Entity(g); if (e == null) return (false, "No shop.");
        var sh = e.Shop;
        var p = sh.Purchases.FirstOrDefault(x => x.Id == id); if (p == null) return (false, "Unknown purchase.");
        if (!Met(p)) return (false, "Not unlocked yet.");
        if (sh.IsPurchased(p)) return (false, "Already bought.");
        int n = Math.Max(1, p.AllowBulkPurchase ? qty : 1);
        n = Math.Min(Math.Min(n, Affordable(sh, p)), sh.CapPurchaseQuantity(p, n));
        if (n <= 0) return (false, "You cannot afford that.");
        var r = sh.ProcessPurchase(p, n);
        string res = r.ToString();
        bool ok = res.Contains("Success", StringComparison.OrdinalIgnoreCase) || res == "Valid" || res == "Ok";
        return ok ? (true, $"Bought {(n > 1 ? n + " × " : "")}{p.DisplayName}") : (false, "Could not buy: " + res);
    }
}
