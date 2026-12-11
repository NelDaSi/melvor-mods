using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using System.Reflection;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Milestones;
using GamesByMalcs.Melvor2.Components.Pets;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.CompletionLog;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.TimeAndWeather;

namespace TaskQueue;

/// <summary>Read-only look at the game's top-bar menus for the phone page: the in-game clock and weather, the quests and the completion log.</summary>
public static class Overview
{
    public static object Info(Game g)
    {
        var all = g.Entities.GetAllObjects();
        return new { time = Time(all), quests = Quests(all), completion = Completion(all) };
    }

    /// <summary>Every skill's Mastery guild: rank, points toward the next rank, tasks done and the bonuses that are unlocked.</summary>
    public static object Mastery(Game g)
    {
        var rows = new List<object>(); var seen = new HashSet<string>();
        void One(string name, MasteryGuildComponent? m)
        {
            if (m == null || !seen.Add(name)) return;
            try
            {
                int done = 0, total = 0;
                foreach (var c in m.Categories.Values) { done += c.CompletedTasks; total += c.TotalTasks; }
                var (cur, need) = m.ProgressToNextRank;
                var bonuses = new List<object>();
                foreach (var b in m.Bonuses)
                {
                    bool on = false; try { on = b.Requirements.AreMet; } catch { }
                    string text = ""; try { text = b.CustomDescription?.ToString() ?? ""; } catch { }
                    bonuses.Add(new { name = b.DisplayName.ToString(), text, on });
                }
                rows.Add(new { name, rank = m.CurrentRank?.DisplayName.ToString(), points = m.CurrentPoints, cur = Math.Round(cur, 1), need = Math.Round(need, 1), tasksDone = done, tasks = total, bonuses });
            }
            catch (Exception ex) { Skills.Log?.Invoke("mastery " + name + ": " + ex.Message); }
        }
        foreach (var o in g.Entities.GetAllObjects())
        {
            string n = (o as GameEntity)?.DisplayName.ToString() ?? o.GetType().Name;
            if (o is IMasteryGuildEntity e) One(n, e.MasteryGuild);
            else if (o is IGroupedMasteryGuildEntity ge) { try { foreach (var kv in ge.MasteryGuilds) One(kv.Key.DisplayName.ToString(), kv.Value); } catch (Exception ex) { Skills.Log?.Invoke("mastery group: " + ex.Message); } }
        }
        return new { skills = rows };
    }

    /// <summary>The plain number statistics of every part of the game that keeps some (kills, time played, items found, ...), skipping the ones still at zero.</summary>
    public static object Statistics(Game g)
    {
        var groups = new List<object>();
        foreach (var o in g.Entities.GetAllObjects())
        {
            if (o is not IStatisticsEntity se) continue;
            try
            {
                var rows = new List<object>(); var seen = new HashSet<string>();
                foreach (var v in se.Statistics.Config.ValueStatistics)
                {
                    double val; string name;
                    try { val = v.Value; name = v.DisplayName; } catch { continue; }
                    if (val == 0 || string.IsNullOrWhiteSpace(name) || !seen.Add(name)) continue;
                    rows.Add(new { name, value = val, text = Pretty(name, val) });
                }
                if (rows.Count > 0) groups.Add(new { name = (o as GameEntity)?.DisplayName.ToString() ?? o.GetType().Name, rows });
            }
            catch (Exception ex) { Skills.Log?.Invoke("statistics " + o.GetType().Name + ": " + ex.Message); }
        }
        return new { groups };
    }

    /// <summary>Pets per skill: which you have found and what each one gives.</summary>
    public static object Pets(Game g)
    {
        var groups = new List<object>(); var seen = new HashSet<string>();
        foreach (var o in g.Entities.GetAllObjects())
        {
            if (o is not IPetsEntity pe) continue;
            try
            {
                var rows = new List<object>();
                foreach (var kv in pe.Pets.ActivePets)
                {
                    string desc = ""; try { desc = kv.Key.Description ?? ""; } catch { }
                    rows.Add(new { name = kv.Key.DisplayName.ToString(), desc, found = kv.Value.IsUnlocked });
                }
                string n = (o as GameEntity)?.DisplayName.ToString() ?? o.GetType().Name;
                if (rows.Count > 0 && seen.Add(n)) groups.Add(new { name = n, found = pe.Pets.UnlockedPetCount, total = rows.Count, rows });
            }
            catch (Exception ex) { Skills.Log?.Invoke("pets " + o.GetType().Name + ": " + ex.Message); }
        }
        return new { groups };
    }

    private static string? NameOf(object m)
    {
        try { var p = m.GetType().GetProperty("DisplayName", BindingFlags.Public | BindingFlags.Instance); return p?.GetValue(m)?.ToString(); }
        catch { return null; }
    }

    /// <summary>The game's Guide: per skill, what unlocks at which level (milestones), and which of them you have reached.</summary>
    public static object Guide(Game g)
    {
        var skills = new List<object>();
        foreach (var o in g.Entities.GetAllObjects())
        {
            try
            {
                var prop = o.GetType().GetProperty("Milestones", BindingFlags.Public | BindingFlags.Instance);
                if (prop?.GetValue(o) is not MilestonesComponent mc) continue;
                var rows = new List<object>();
                foreach (var m in mc.MilestonesSortedByLevel)
                {
                    if (!m.ShowInMilestones) continue;
                    string? name = NameOf(m); if (string.IsNullOrWhiteSpace(name)) continue;
                    int level = m.Requirements.Conditions.OfType<LevelCondition>().Select(c => c.Level).DefaultIfEmpty(0).Max();
                    bool met = false; try { met = m.Requirements.AreMet; } catch { }
                    rows.Add(new { name, level, met, category = m.Category?.DisplayName.ToString() });
                }
                if (rows.Count > 0) skills.Add(new { name = (o as GameEntity)?.DisplayName.ToString() ?? o.GetType().Name, level = SkillLevel(o), rows });
            }
            catch (Exception ex) { Skills.Log?.Invoke("guide " + o.GetType().Name + ": " + ex.Message); }
        }
        return new { skills };
    }

    private static int SkillLevel(object entity)
    {
        try { var e = entity.GetType().GetProperty("Experience", BindingFlags.Public | BindingFlags.Instance)?.GetValue(entity); return Convert.ToInt32(e?.GetType().GetProperty("Level")?.GetValue(e) ?? 0); }
        catch { return 0; }
    }

    /// <summary>Per-item numbers (found, sold, gained, spent ...) added up over every part of the game, filtered by name, biggest first.</summary>
    public static object ItemStats(Game g, string q)
    {
        var byItem = new Dictionary<string, Dictionary<string, double>>(); var icons = new Dictionary<string, string>();
        foreach (var o in g.Entities.GetAllObjects())
        {
            if (o is not IStatisticsEntity se) continue;
            try
            {
                foreach (var st in se.Statistics.Config.ItemStatistics)
                {
                    string stat; try { stat = st.DisplayName; } catch { continue; }
                    if (string.IsNullOrWhiteSpace(stat)) continue;
                    foreach (var kv in st.Values)
                    {
                        if (kv.Value == 0) continue;
                        string name = kv.Key.DisplayName.ToString();
                        if (!string.IsNullOrWhiteSpace(q) && !name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!byItem.TryGetValue(name, out var d)) byItem[name] = d = new Dictionary<string, double>();
                        d[stat] = (d.TryGetValue(stat, out var cur) ? cur : 0) + kv.Value;
                        icons[name] = "i:" + kv.Key.Id;
                    }
                }
            }
            catch (Exception ex) { Skills.Log?.Invoke("item stats " + o.GetType().Name + ": " + ex.Message); }
        }
        var rows = byItem.OrderByDescending(kv => kv.Value.Values.Max()).Take(60)
            .Select(kv => new { name = kv.Key, icon = icons[kv.Key], stats = kv.Value.OrderByDescending(x => x.Value).Select(x => new { name = x.Key, value = x.Value }).ToList() }).ToList();
        return new { total = byItem.Count, rows };
    }

    private static string Dur(double ms)
    {
        var t = TimeSpan.FromMilliseconds(ms);
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays}d {t.Hours}h";
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes}m";
        if (t.TotalMinutes >= 1) return $"{(int)t.TotalMinutes}m {t.Seconds}s";
        return $"{(int)t.TotalSeconds}s";
    }

    /// <summary>The game keeps durations as milliseconds, the character's age and creation date as .NET ticks: say them in words. Null for plain numbers.</summary>
    private static string? Pretty(string name, double v)
    {
        try
        {
            if (name.Contains("Creation Date")) return new DateTime((long)v, DateTimeKind.Utc).ToLocalTime().ToString("d MMM yyyy");
            if (name.Contains("Character Age")) return Dur(TimeSpan.FromTicks((long)v).TotalMilliseconds);
            if (name.Contains("Playtime") || name.Contains("Time Spent") || name.Contains("Time Training") || name.EndsWith("Time")) return Dur(v);
        }
        catch { }
        return null;
    }

    private static object? Time(IEnumerable<object> all)
    {
        try
        {
            var e = all.OfType<TimeAndWeatherEntity>().FirstOrDefault(); if (e == null) return null;
            var t = e.TimeOfDay; var w = e.Weather;
            return new
            {
                clock = t.CurrentTime.ToString(@"hh\:mm"),
                segment = t.CurrentSegment?.DisplayName.ToString(),
                next = t.NextSegment?.DisplayName.ToString(),
                weather = w?.CurrentWeather?.DisplayName.ToString(),
            };
        }
        catch (Exception ex) { Skills.Log?.Invoke("overview time: " + ex.Message); return null; }
    }

    private static object? Quests(IEnumerable<object> all)
    {
        try
        {
            var e = all.OfType<QuestsEntity>().FirstOrDefault(); if (e == null) return null;
            var q = e.Quests;
            var cats = new List<object>();
            foreach (var c in q.Categories.Values)
            {
                var list = new List<object>();
                foreach (var a in c.Quests)
                {
                    string state = a.State.ToString();
                    string? step = null;
                    try { step = a.ActiveSteps.FirstOrDefault()?.Description.ToString(); } catch { }
                    list.Add(new { name = a.DisplayName.ToString(), state, unlocked = a.IsUnlocked, pct = Math.Round(a.ProgressPercent, 1), step, desc = a.Description.ToString() });
                }
                cats.Add(new { name = c.DisplayName.ToString(), done = c.CompletedCount, total = c.Quests.Count, quests = list });
            }
            return new { done = q.CompletedQuestCount, total = q.QuestCount, steps = q.CompletedQuestStepCount, categories = cats };
        }
        catch (Exception ex) { Skills.Log?.Invoke("overview quests: " + ex.Message); return null; }
    }

    private static double Pct(CompletionProgress p)
    {
        try { double max = Convert.ToDouble(p.MaximumCount.GetSum()), cur = Convert.ToDouble(p.CurrentCount.GetSum()); return max <= 0 ? 0 : Math.Round(cur / max * 100, 2); }
        catch { return 0; }
    }

    private static object? Completion(IEnumerable<object> all)
    {
        try
        {
            var e = all.OfType<CompletionLogEntity>().FirstOrDefault(); if (e == null) return null;
            var parts = new List<object>();
            void Add(string name, Func<double> f) { try { parts.Add(new { name, pct = f() }); } catch (Exception ex) { Skills.Log?.Invoke("overview completion " + name + ": " + ex.Message); } }
            Add("Skills", () => Pct(e.SkillCompletion.Progress));
            Add("Items", () => Pct(e.ItemCompletion.Progress));
            Add("Mastery guild", () => Pct(e.MasteryGuildCompletion.Progress));
            Add("Pets", () => Pct(e.PetsCompletion.Progress));
            Add("Enemies", () => Pct(e.EnemyCompletion.Progress));
            Add("Quests", () => Pct(e.QuestsCompletion.Progress));
            return new { total = Math.Round(e.Completion.TotalProgressTrue, 2), baseGame = Math.Round(e.Completion.TotalProgressBaseGame, 2), parts };
        }
        catch (Exception ex) { Skills.Log?.Invoke("overview completion: " + ex.Message); return null; }
    }
}
