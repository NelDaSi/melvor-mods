using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Items;

namespace TaskQueue;

/// <summary>"Plan an item": turns "I want N of X" into the steps that make it, ingredients first.</summary>
internal static class Planner
{
    public sealed class Result
    {
        public List<QueueEntry> Steps { get; } = new();
        public List<string> Lines { get; } = new();
        public List<string> Missing { get; } = new();
    }

    private const int MaxDepth = 5;

    public static Result Plan(Game g, List<SkillTarget> targets, string itemId, int qty)
    {
        var res = new Result();
        if (!g.Data.TryGetObject<Item>(itemId, out var item) || item == null) { res.Missing.Add("unknown item"); return res; }
        var producers = targets.Where(t => (t.Product != null || t.Provides != null) && t.Instant == null && !t.IsCombat && t.Unlocked).ToList();
        var owned = new Dictionary<Item, int>(); // what the bank still has, spent as we plan
        int Own(Item i) { if (!owned.TryGetValue(i, out var n)) owned[i] = n = Math.Max(0, Skills.CountItem(g, i.Id)); return n; }
        var path = new HashSet<Item>();

        void Make(Item it, int need, int total, int depth)
        {
            var t = producers.FirstOrDefault(x => x.Product == it) ?? producers.FirstOrDefault(x => x.Product == null && x.Provides != null && x.Provides!().Contains(it));
            if (t == null) { res.Missing.Add($"{need:N0} {it.DisplayName} (nothing you can use makes it)"); return; }
            if (!path.Add(it)) { res.Missing.Add($"{it.DisplayName} (circular recipe)"); return; }
            if (t.Ingredients != null)
            {
                int crafts = (need + t.ProductQty - 1) / t.ProductQty;
                if (t.Skill == "Cooking") crafts += Math.Max(1, crafts / 5); // cooking can burn food: bring a fifth extra
                foreach (var (ing, per) in t.Ingredients())
                {
                    int want = per * crafts, have = Own(ing), use = Math.Min(have, want);
                    owned[ing] = have - use;
                    if (want - use > 0)
                    {
                        if (depth >= MaxDepth) res.Missing.Add($"{want - use:N0} {ing.DisplayName} (recipe chain too deep)");
                        else Make(ing, want - use, want, depth + 1);
                    }
                }
            }
            path.Remove(it);
            if (t.Product != null)
            {
                res.Steps.Add(new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name, Rule = RuleType.Gain, Value = Math.Max(1, need) });
                res.Lines.Add($"{t.Skill}: {t.Name} — gain {need:N0} {it.DisplayName}");
            }
            else
            {   // a source without a main product (fishing): run until the bank holds enough
                res.Steps.Add(new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name, Rule = RuleType.ItemAtLeast, Value = Math.Max(1, total), ItemId = it.Id, ItemName = it.DisplayName.ToString() });
                res.Lines.Add($"{t.Skill}: {t.Name} — until you own {total:N0} {it.DisplayName}");
            }
        }

        Make(item, qty, qty, 0);
        return res;
    }
}
