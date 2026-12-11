using System.Text.Json;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>What the Phone Remote mod sees of the game and the queue: a JSON snapshot and a small set of commands. Runs on the main thread.</summary>
internal sealed class PhoneApi : IPhoneBridge
{
    private static readonly JsonSerializerOptions Opt = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly IModContext _ctx; private readonly QueueModel _model; private readonly Runner _runner;
    private SkillTarget? _manual;

    public PhoneApi(IModContext ctx, QueueModel model, Runner runner) { _ctx = ctx; _model = model; _runner = runner; }
    /// <summary>Set after construction: its recent events (queue finished, step failed, safety pause) go to the phone page.</summary>
    public Notifier? Notify { get; set; }

    private static string J(object o) => JsonSerializer.Serialize(o, Opt);
    private static string Reply(bool ok, string msg, object? data = null) => J(new { ok, msg, data });

    private static string RuleName(RuleType r) => r.ToString();

    public string State()
    {
        if (_ctx.CurrentGame is not Game g) return J(new { ready = false, message = "Open a character in the game first." });
        var targets = _runner.TargetsFor(g);
        var cur = _runner.Current;
        SkillTarget? running = null;
        // the game reports one running action per skill, not per target: prefer what the queue or the phone started
        var known = cur != null ? targets.FirstOrDefault(t => t.Skill == cur.Skill && t.Id == cur.TargetId) : _manual;
        if (known != null) { try { if (known.IsRunning()) running = known; } catch (Exception ex) { Diag.Swallowed("Phone.IsRunning", ex); } }
        if (running == null)
            foreach (var t in targets) { if (t.Instant != null || t.NeedsItem) continue; bool on = false; try { on = t.IsRunning(); } catch (Exception ex) { Diag.Swallowed("Phone.IsRunning", ex); } if (on) { running = t; break; } }
        bool guessed = running != null && !ReferenceEquals(running, known);
        bool fighting = running?.IsCombat == true;
        double? hp = Skills.PlayerHpPercent(g); int food = Skills.FoodCount(g); int free = Skills.BankFreeSlots(g); long gold = Skills.Gold(g);

        string Prod(QueueEntry e) => targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId)?.Product?.DisplayName.ToString() ?? "";
        var entries = _model.Entries.Select((e, i) =>
        {
            string pn = Prod(e);
            return new
            {
                i, group = e.GroupId, groupName = e.GroupName, keep = e.IsKeep(), off = e.IsOff(),
                skill = e.Skill, target = e.TargetName,
                rule = e.Describe(pn == "" ? null : pn), when = e.DescribeWhen(pn == "" ? null : pn),
                state = e.State.ToString(), note = e.Note, running = ReferenceEquals(e, cur),
            };
        }).ToList();

        var warnings = new List<object>();
        bool pending = _model.Entries.Any(e => e.IsOrdered() && e.State == EntryState.Pending);
        if (running == null && _runner.State == RunnerState.Idle && pending) warnings.Add(new { text = "Nothing is running. The queue has steps waiting.", fix = new { cmd = "start", label = "Start the queue" } });
        else if (running == null && _runner.State == RunnerState.Idle) warnings.Add(new { text = "Nothing is running.", fix = (object?)null });
        if (_runner.State == RunnerState.Paused) warnings.Add(new { text = _runner.Status, fix = new { cmd = "start", label = "Resume" } });
        if (fighting && food == 0) warnings.Add(new { text = "Out of combat food.", fix = (object?)null });
        else if (fighting && food >= 0 && food < 10) warnings.Add(new { text = $"Only {food} food left.", fix = (object?)null });
        if (fighting && hp is double h && h < 35) warnings.Add(new { text = $"HP is low ({h:0}%).", fix = (object?)null });
        if (free < 5) warnings.Add(new { text = $"Bank almost full ({free} free slots).", fix = (object?)null });

        return J(new
        {
            ready = true,
            runner = new
            {
                state = _runner.State.ToString(), status = _runner.Status, progress = _runner.Progress, fraction = _runner.Fraction, idling = _runner.Idling,
                current = cur == null ? null : $"{cur.Skill}: {cur.TargetName}",
            },
            running = running == null ? null : new { skill = running.Skill, name = guessed ? running.Skill : running.Name, combat = running.IsCombat, icon = running.IsCombat ? null : running.Product != null ? "i:" + running.Product.Id : null },
            player = new { hp, food, gold, bankFree = free, fighting },
            combat = Skills.CombatInfo(g),
            cycle = Gear.Cycle(g),
            farmReady = Farm.Ready(g),
            level = running != null && !running.IsCombat ? running.Level() : (int?)null,
            warnings,
            entries,
            guards = _model.Guards.Select((gd, i) => new { i, text = gd.Verb() + " if " + gd.Describe(), enabled = gd.Enabled }).ToList(),
            events = Notify?.Recent.Select(x => new { id = x.Id, at = x.At.ToString("HH:mm"), title = x.Title, text = x.Text, bad = x.Bad }).ToList(),
        });
    }

    public string Command(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json); var a = doc.RootElement;
            string cmd = a.TryGetProperty("cmd", out var c) ? c.GetString() ?? "" : "";
            int Int(string k, int def = -1) => a.TryGetProperty(k, out var v) && v.TryGetInt32(out var n) ? n : def;
            string Str(string k) => a.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
            bool Bool(string k) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
            QueueEntry? Entry() { int i = Int("i"); return i >= 0 && i < _model.Entries.Count ? _model.Entries[i] : null; }
            if (_ctx.CurrentGame is not Game g) return Reply(false, "Open a character in the game first.");
            switch (cmd)
            {
                case "start": _manual = null; _runner.Start(); return Reply(true, _runner.Status);
                case "pause": _runner.Pause(); return Reply(true, "Paused");
                case "stop": { _runner.Pause(); try { _manual?.Stop(); } catch (Exception ex) { Diag.Swallowed("Phone.Stop", ex); } _manual = null; StopAny(g); return Reply(true, "Stopped"); }
                case "runfrom": { var e = Entry(); if (e == null) return Reply(false, "No such step."); _runner.RunFrom(e); return Reply(true, "Running from this step"); }
                case "remove": { var e = Entry(); if (e == null) return Reply(false, "No such step."); _model.Remove(e); return Reply(true, "Removed"); }
                case "move": { var e = Entry(); if (e == null) return Reply(false, "No such step."); _model.Move(e, Int("d", 1) < 0 ? -1 : 1); return Reply(true, "Moved"); }
                case "keep":
                    {   // switch a keep-stocked group on or off
                        string gid = Str("group"); if (!_model.Entries.Any(e => e.GroupId == gid)) return Reply(false, "No such group.");
                        _model.SetGroupOff(gid, !Bool("on")); if (Bool("on")) _runner.WakeIfWaiting(); return Reply(true, Bool("on") ? "Group on" : "Group off");
                    }
                case "clearfinished": _model.ClearFinished(); return Reply(true, "Finished steps cleared");
                case "resetall": _model.ResetAll(); return Reply(true, "All steps reset");
                case "guard": { int i = Int("i"); if (i < 0 || i >= _model.Guards.Count) return Reply(false, "No such rule."); _model.Guards[i].Enabled = Bool("on"); _model.Touch(); return Reply(true, "Updated"); }
                case "loadout": { var (ok, m) = Gear.Loadout(g, Str("id")); return Reply(ok, m); }
                case "prayer": { var (ok, m) = Gear.Prayer(g, Str("id")); return Reply(ok, m); }
                case "spell": { var (ok, m) = Gear.Spell(g, Str("id")); return Reply(ok, m); }
                case "gear": return Reply(true, "", Gear.Info(g));
                case "gearoptions": return Reply(true, "", Gear.Options(g, Str("slot")));
                case "equip": { var (ok, m) = Gear.Equip(g, Str("id"), Str("slot")); return Reply(ok, m); }
                case "unequip": { var (ok, m) = Gear.Unequip(g, Str("id")); return Reply(ok, m); }
                case "icons": { var o = new Dictionary<string, string>(); if (a.TryGetProperty("keys", out var ks)) foreach (var k in ks.EnumerateArray().Take(60)) { var key = k.GetString() ?? ""; var png = Gear.Icon(g, key); if (png != null) o[key] = png; } return Reply(true, "", o); }
                case "skills": return Reply(true, "", Gear.SkillList(g));
                case "sell":
                {
                    var bank = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
                    if (!g.Data.TryGetObject<GamesByMalcs.Melvor2.Data.Items.Item>(Str("id"), out var item) || item == null) return Reply(false, "Unknown item.");
                    int have = bank.Inventory.GetQuantity(item); if (have <= 0) return Reply(false, "None left.");
                    int n = a.TryGetProperty("qty", out var qv) && qv.TryGetInt32(out var q) && q > 0 ? Math.Min(q, have) : have;
                    bank.ItemSales.SellItem(item, bank.ItemSales.GetItemStats(item), n);
                    return Reply(true, $"Sold {n:N0} {item.DisplayName}");
                }
                case "mastery": return Reply(true, "", Overview.Mastery(g));
                case "statistics": return Reply(true, "", Overview.Statistics(g));
                case "guide": return Reply(true, "", Overview.Guide(g));
                case "shop": return Reply(true, "", Shop.Info(g));
                case "shopbuy": { var (ok, m) = Shop.Buy(g, Str("id"), Math.Max(1, Int("qty", 1))); return Reply(ok, m); }
                case "pets": return Reply(true, "", Overview.Pets(g));
                case "itemstats": return Reply(true, "", Overview.ItemStats(g, Str("q")));
                case "overview": return Reply(true, "", Overview.Info(g));
                case "farm": return Reply(true, "", Farm.Info(g));
                case "farmdo": { var (ok, m) = Farm.Do(g, Str("action"), Str("plot"), Str("recipe")); return Reply(ok, m); }
                case "eat": Skills.EatOnce(g); return Reply(true, "Ate once");
                case "catalog": return Reply(true, "", Catalog(g));
                case "bank": return Reply(true, "", Bank(g, Str("q")));
                case "play":
                    {   // start a skill target right now (outside the queue)
                        var t = _runner.TargetsFor(g).FirstOrDefault(x => x.Skill == Str("skill") && x.Id == Str("id") && x.Instant == null && !x.NeedsItem);
                        if (t == null) return Reply(false, "Unknown target.");
                        _runner.Pause(); StopAny(g);
                        bool ok = t.Start(); _manual = ok ? t : null;
                        return Reply(ok, ok ? $"Started {t.Name}" : "The game refused (level too low?)");
                    }
                case "add":
                    {
                        var t = _runner.TargetsFor(g).FirstOrDefault(x => x.Skill == Str("skill") && x.Id == Str("id") && x.Instant == null && !x.NeedsItem);
                        if (t == null) return Reply(false, "Unknown target.");
                        var rule = Str("rule") switch { "gain" => RuleType.Gain, "own" => RuleType.OwnAtLeast, "level" => RuleType.LevelReach, "minutes" => RuleType.Minutes, "kills" => RuleType.Kills, "once" => RuleType.Once, _ => RuleType.Forever };
                        int val = Math.Max(1, Int("value", 1));
                        if (rule is RuleType.Gain or RuleType.OwnAtLeast && t.Product == null) return Reply(false, "This target has no item to count. Pick minutes or until stopped.");
                        if (rule == RuleType.Kills && !t.IsCombat) return Reply(false, "Kills only apply to fights.");
                        _model.Add(new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name, Rule = rule, Value = val });
                        return Reply(true, "Added to the queue");
                    }
                default: return Reply(false, "Unknown command: " + cmd);
            }
        }
        catch (Exception ex) { _ctx.Log.Error("phone command failed", ex); return Reply(false, "Error: " + ex.Message); }
    }

    private static bool SafeRunning(SkillTarget t) { try { return t.IsRunning(); } catch { return false; } }

    /// <summary>Stop whatever the game is doing.</summary>
    private void StopAny(Game g)
    {
        foreach (var t in _runner.TargetsFor(g)) { if (t.Instant != null || t.NeedsItem) continue; try { if (t.IsRunning()) t.Stop(); } catch (Exception ex) { Diag.Swallowed("Phone.StopAny", ex); } }
    }

    private object Catalog(Game g) =>
        _runner.TargetsFor(g).Where(t => t.Instant == null && !t.NeedsItem)
            .GroupBy(t => t.Skill).Select(sk => new
            {
                skill = sk.Key,
                targets = sk.Select(t => new { id = t.Id, name = t.Name, unlocked = t.Unlocked, product = t.Product != null, combat = t.IsCombat, icon = t.IsCombat ? "e:" + t.Id : t.Product != null ? "i:" + t.Product.Id : null, group = t.Group, shortName = t.Short, detail = t.Detail, running = SafeRunning(t) }).ToList(),
            }).ToList();

    private object Bank(Game g, string q)
    {
        var inv = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First().Inventory;
        var items = inv.Stacks.Where(s => !s.IsPlaceholder && s.Quantity > 0)
            .Select(s => new { id = s.Item.Id, each = s.Quantity > 0 ? s.StackValue / s.Quantity : 0, icon = "i:" + s.Item.Id, name = s.Item.DisplayName.ToString(), qty = s.Quantity, value = s.StackValue });
        if (!string.IsNullOrWhiteSpace(q)) items = items.Where(i => i.name.Contains(q, StringComparison.OrdinalIgnoreCase));
        var list = items.OrderByDescending(i => i.qty).Take(80).ToList();
        return new { slotsUsed = inv.StackCount, slotsMax = inv.MaxStacks, gold = Skills.Gold(g), items = list };
    }
}
