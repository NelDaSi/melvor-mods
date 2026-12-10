using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using MelvorMods;

namespace AutoInventory;

/// <summary>Moves bank stacks into one tab per category. All the game's own bank calls are used (add tab, rename, move stack, remove tab), so nothing is saved by the mod itself: the bank keeps the tabs like tabs you made by hand.</summary>
internal sealed class Organizer
{
    private readonly IModContext _ctx;
    private readonly Func<string, bool> _enabled;     // category id -> is it switched on
    private static readonly System.Reflection.MethodInfo? MoveFrom =
        typeof(BankInventoryComponent).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .FirstOrDefault(m => m.Name == "MoveStackToTab" && m.GetParameters().Length == 3);

    public Organizer(IModContext ctx, Func<string, bool> enabled) { _ctx = ctx; _enabled = enabled; }

    public BankInventoryComponent? Bank() =>
        _ctx.CurrentGame is Game g ? g.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault()?.Inventory : null;

    public sealed record Plan(Dictionary<string, int> Counts, int Unmatched, int Total);

    /// <summary>What a full tidy would do: how many stacks go to each category.</summary>
    public Plan Preview()
    {
        var b = Bank(); var counts = new Dictionary<string, int>(); int none = 0, total = 0;
        if (b == null) return new(counts, 0, 0);
        foreach (var s in b.Stacks) { total++; var c = Classifier.Of(s.Item); if (c == null || !_enabled(c)) none++; else counts[c] = counts.GetValueOrDefault(c) + 1; }
        return new(counts, none, total);
    }

    /// <summary>Find the tab for a category: by its name, else by one of its aliases (that tab is renamed to the category's name). null if there is none yet.</summary>
    private static int FindTab(BankInventoryComponent b, Category c)
    {
        for (int i = 1; i < b.InventoryTabs.Count; i++) if (string.Equals(b.InventoryTabs[i].Label, c.Tab, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static int AliasTab(BankInventoryComponent b, Category c, HashSet<int> taken)
    {
        for (int i = 1; i < b.InventoryTabs.Count; i++)
            if (!taken.Contains(i) && c.Aliases.Any(a => string.Equals(b.InventoryTabs[i].Label, a, StringComparison.OrdinalIgnoreCase))) return i;
        return -1;
    }

    /// <summary>Make sure the category has a tab, in category order, and return its index.</summary>
    private int EnsureTab(BankInventoryComponent b, Category c)
    {
        int ix = FindTab(b, c);
        if (ix < 0)
        {
            var mine = Classifier.All.Select(x => FindTab(b, x)).Where(i => i > 0).ToHashSet();
            ix = AliasTab(b, c, mine);
            if (ix > 0) b.InventoryTabs[ix].Label = c.Tab;
            else { b.AddNewTab(); ix = b.InventoryTabs.Count - 1; b.InventoryTabs[ix].Label = c.Tab; }
        }
        // keep the tabs in category order, right after the backpack
        int want = 1 + Classifier.All.TakeWhile(x => x.Id != c.Id).Count(x => { int f = FindTab(b, x); return f > 0 && f != ix; });
        if (ix != want && want < b.InventoryTabs.Count) { b.MoveTab(ix, want); ix = want; }
        return FindTab(b, c);
    }

    /// <summary>Move every stack of the item to the tab. Returns how many stacks moved.</summary>
    private static bool MoveStack(BankInventoryComponent b, int fromTab, int stackIx, int toTab)
    {
        if (fromTab == toTab) return false;
        if (MoveFrom != null) { MoveFrom.Invoke(b, new object[] { b.InventoryTabs[fromTab], stackIx, toTab }); return true; }
        int sel = b.InventoryTabs.IndexOf(b.SelectedTab);     // fallback: the public call works on the selected tab
        b.SelectTabAt(fromTab); b.MoveStackToTab(stackIx, toTab); b.SelectTabAt(sel); return true;
    }

    /// <summary>
    /// Sort the bank into category tabs. <paramref name="everything"/> = also pull items out of tabs you made yourself (and send items no
    /// category fits back to the backpack, then remove the tabs that end up empty); otherwise only the backpack's items are filed.
    /// </summary>
    public string Tidy(bool everything, bool sort)
    {
        var b = Bank(); if (b == null) return "Open a character first.";
        if (b.IsConfigurationLocked) return "The bank's tabs are locked in the game's settings. Unlock them first.";
        int moved = 0, made = 0, tabsBefore = b.InventoryTabs.Count;
        var touched = new HashSet<string>();
        foreach (var cat in Classifier.All)
        {
            if (!_enabled(cat.Id)) continue;
            for (int guard = 0; guard < 5000; guard++)
            {
                // find the next stack that belongs to this category and is in the wrong place
                int dest = FindTab(b, cat), fromTab = -1, ix = -1;
                for (int t = 0; t < b.InventoryTabs.Count && fromTab < 0; t++)
                {
                    if (t == dest) continue;
                    if (!everything && t != 0) continue;
                    var st = b.InventoryTabs[t].Stacks;
                    for (int s = 0; s < st.Count; s++) if (Classifier.Of(st[s].Item) == cat.Id && (everything || t == 0)) { fromTab = t; ix = s; break; }
                }
                if (fromTab < 0) break;
                if (dest < 0) { EnsureTab(b, cat); made++; continue; }   // making or reordering a tab renumbers them: look again before moving
                if (!MoveStack(b, fromTab, ix, dest)) break;
                moved++; touched.Add(cat.Id);
            }
        }
        if (everything)
        {   // stacks no category wants go back to the backpack; then drop the tabs that are now empty
            for (int t = b.InventoryTabs.Count - 1; t >= 1; t--)
            {
                bool mine = Classifier.All.Any(c => string.Equals(b.InventoryTabs[t].Label, c.Tab, StringComparison.OrdinalIgnoreCase));
                var st = b.InventoryTabs[t].Stacks;
                if (!mine) { while (st.Count > 0) { MoveStack(b, t, 0, 0); moved++; } }
            }
            for (int t = b.InventoryTabs.Count - 1; t >= 1; t--) if (b.InventoryTabs[t].StackCount == 0) b.RemoveTab(t);
        }
        if (sort) { try { b.SortItemsInAllTabs(); } catch (Exception ex) { _ctx.Log.Warn("auto-inventory: sort failed: " + ex.Message); } }
        // give each tab an icon from its contents
        for (int t = 1; t < b.InventoryTabs.Count; t++) { var tab = b.InventoryTabs[t]; if (tab.Stacks.Count > 0 && (tab.IconItem == null || !tab.Stacks.Any(x => x.Item == tab.IconItem))) { try { tab.IconItem = tab.Stacks[0].Item; } catch { } } }
        _ctx.Log.Info($"auto-inventory: tidy moved {moved} stack(s); tabs {tabsBefore} -> {b.InventoryTabs.Count}");
        return moved == 0 ? "Everything was already in the right place." : $"Moved {moved} stack{(moved == 1 ? "" : "s")}; the bank now has {b.InventoryTabs.Count} tabs.";
    }

    /// <summary>Per-frame upkeep: file anything that landed in the backpack. Cheap when nothing is there.</summary>
    public string? FileNew(bool sort)
    {
        var b = Bank(); if (b == null || b.IsConfigurationLocked || b.InventoryTabs.Count == 0) return null;
        if (!b.InventoryTabs[0].Stacks.Any(s => { var c = Classifier.Of(s.Item); return c != null && _enabled(c); })) return null;
        return Tidy(everything: false, sort);
    }
}
