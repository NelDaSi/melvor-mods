using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Items;

namespace TaskQueue;

/// <summary>Targets and facts that are not one game action: the Wait step, "best XP per hour" picks, skill XP, selling the junk list.</summary>
internal static partial class Skills
{
    /// <summary>Skills that get a "★ Best XP/h" target (gathering skills where one target is simply better than another).</summary>
    public static readonly string[] BestSkills = { "Woodcutting", "Mining", "Fishing", "Thieving" };
    public const string BestId = "*best";

    private static void AddExtras(Game g, List<SkillTarget> list)
    {
        // Wait: nothing is started or stopped; the character keeps doing what it does until the step's rule (minutes or a time of day) is met
        list.Add(new SkillTarget
        {
            Skill = "Wait", Id = "wait", Name = "Wait (keep doing what I do)",
            Level = () => 0, Count = _ => 0, Start = () => true, IsRunning = () => true, Stop = () => { },
        });
        foreach (var skill in BestSkills)
        {
            int first = list.FindIndex(t => t.Skill == skill);
            if (first < 0 || !list.Any(t => t.Skill == skill && t.Unlocked)) continue;
            var lvl = list[first].Level;
            list.Insert(first, new SkillTarget
            {
                Skill = skill, Id = BestId, Name = "★ Best XP/h (picks for me)",
                Level = lvl, Count = _ => 0, Start = () => false, IsRunning = () => false, Stop = () => { },
            });
        }
    }

    private static readonly Dictionary<Type, PropertyInfo?> _xpProp = new();

    /// <summary>The skill's total XP (from its entity's Experience component), or -1 when the skill has none (combat, sell…).</summary>
    public static double SkillXp(Game g, string skill)
    {
        if (skill is "Combat" or "Wait" or "Sell" or "Equip") return -1;
        try
        {
            foreach (var ent in g.Entities.GetAllObjects())
            {
                var ty = ent.GetType(); if (ty.Name != skill + "Entity") continue;
                if (!_xpProp.TryGetValue(ty, out var p)) _xpProp[ty] = p = ty.GetProperty("Experience");
                if (p?.GetValue(ent) is GamesByMalcs.Melvor2.Components.Experience.ExperienceComponent xp) return xp.Xp;
            }
        }
        catch (Exception ex) { Diag.Swallowed("Skills.SkillXp", ex); }
        return -1;
    }

    /// <summary>Sell every item on the junk list (all of it). Returns what was sold, for the status line.</summary>
    public static string SellJunk(Game g, IEnumerable<JunkItem> junk)
    {
        var sold = new List<string>();
        foreach (var j in junk)
        {
            try { var (ok, note) = SellItem(g, new QueueEntry { ItemId = j.ItemId, Value = 0 }); if (ok && note.StartsWith("sold")) sold.Add(note[5..]); }
            catch (Exception ex) { Diag.Swallowed("Skills.SellJunk", ex); }
        }
        return sold.Count == 0 ? "" : "sold " + string.Join(", ", sold);
    }
}
