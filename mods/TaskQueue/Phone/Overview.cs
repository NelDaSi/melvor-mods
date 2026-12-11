using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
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
