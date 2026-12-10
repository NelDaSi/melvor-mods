using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

internal enum RunnerState { Idle, Running, Paused }

/// <summary>Runs the queue: starts each entry in order and moves on when its rule is met.</summary>
internal sealed class Runner
{
    private readonly IModContext _ctx;
    private readonly QueueModel _model;
    private QueueEntry? _current;
    private SkillTarget? _target;
    private int _baseline, _killBaseline, _deathBaseline;
    private double _xpBaseline;
    /// <summary>A step has started since the queue was last started (so "queue finished" is worth telling).</summary>
    private bool _ranSomething;
    private ulong _junkAt;
    public History? History { get; set; }
    public Notifier? Notify { get; set; }
    private ulong _startedMs;
    private int _frames;
    private int _notRunningChecks;
    /// <summary>The queue has nothing in order left but keep-stocked groups are on: the idle action runs and the groups are watched.</summary>
    private bool _idling, _waitForKeep;
    /// <summary>Nothing in order is left; only the keep-stocked groups are being watched.</summary>
    public bool Idling => _idling;
    private readonly Dictionary<QueueEntry, ulong> _cooldown = new();
    private List<SkillTarget>? _allCache; private Game? _allGame; private ulong _allAt;
    private readonly Pace _pace;

    private RunnerState _state = RunnerState.Idle;
    public RunnerState State { get => _state; private set { _state = value; _model.WasRunning = value == RunnerState.Running; } }
    private bool _resumePending;
    private Game? _resumeGame;
    private int _resumeFrames;
    public string Status { get; private set; } = "Idle";
    /// <summary>How far the running step is (text and 0..1), for the window.</summary>
    public string Progress { get; private set; } = "";
    public double Fraction { get; private set; }
    public event Action? Changed;

    public Runner(IModContext ctx, QueueModel model, Pace pace)
    {
        _ctx = ctx; _model = model; _pace = pace; ctx.Frame += OnFrame; Skills.Log = ctx.Log.Info;
        _resumePending = model.WasRunning && ctx.Settings.GetBool("resume");
        model.BeforeSave += () =>
        {
            if (_current == null || State != RunnerState.Running) return;
            _current.RunBase = _baseline; _current.RunKills = Skills.KillCount - _killBaseline;
            _current.RunElapsedMs = Godot.Time.GetTicksMsec() - _startedMs; _current.RunXpBase = _xpBaseline;
        };
    }

    public void Start()
    {
        if (_ctx.CurrentGame is not Game) { Status = "Open a character first."; Changed?.Invoke(); return; }
        _idling = false; _waitForKeep = false; State = RunnerState.Running; Status = "Starting…"; Advance();
    }

    public QueueEntry? Current => _current;

    /// <summary>A keep-stocked group was switched on: if the queue stopped only because all of them were off, carry on.</summary>
    public void WakeIfWaiting() { if (_waitForKeep && State == RunnerState.Idle) Start(); }

    /// <summary>Jump to an entry: what runs is stopped, the steps before it are skipped this round, it and the ones after start afresh.</summary>
    public void RunFrom(QueueEntry entry)
    {
        if (_ctx.CurrentGame is not Game) { Status = "Open a character first."; Changed?.Invoke(); return; }
        int idx = _model.Entries.IndexOf(entry); if (idx < 0) return;
        try { _target?.Stop(); } catch (Exception ex) { Diag.Swallowed("Runner.Stop", ex); }
        _current = null; _target = null; _idling = false;
        for (int i = 0; i < _model.Entries.Count; i++)
        {
            var e = _model.Entries[i]; e.Resume = false;
            if (i < idx) { if (!e.IsOrdered()) continue; if (e.State is EntryState.Pending or EntryState.Running) { e.State = EntryState.Skipped; e.Note = "skipped: run from step " + (idx + 1); } }
            else { e.State = EntryState.Pending; e.Note = ""; }
        }
        _model.Touch(); Start();
    }

    public void Pause()
    {
        if (State != RunnerState.Running) return;
        State = RunnerState.Paused; Status = "Paused";
        _idling = false;
        if (_current != null) { Record(_current, _target, "Stopped", "paused"); _current.State = EntryState.Pending; }
        try { _target?.Stop(); } catch (Exception ex) { Diag.Swallowed("Runner.Stop", ex); }
        _current = null; _target = null;
        _model.Touch(); Changed?.Invoke();
    }

    private void OnFrame()
    {
        ++_frames;
        if (_resumePending) { try { TryResume(); } catch (Exception ex) { _ctx.Log.Error("queue resume failed", ex); _resumePending = false; } return; }
        if (State != RunnerState.Running) return;
        if (_frames % 4 == 0) { try { if (CheckGuards()) return; } catch (Exception ex) { _ctx.Log.Error("guard check failed", ex); } }
        if (_frames % 600 == 0) _model.Save(); // keeps the saved progress fresh in case the game is closed without a clean shutdown
        if (_frames % 12 != 0) return;
        try { Tick(); } catch (InvalidOperationException ex) { _ctx.Log.Warn("queue step cannot run: " + ex.Message); Fail("error: " + ex.Message); } catch (Exception ex) { _ctx.Log.Error("queue tick failed", ex); Fail("error: " + ex.Message); }
    }

    /// <summary>Dev only: forget the in-memory run the way a restart would (the game's action keeps going) and resume from the saved state.</summary>
    /// <summary>Dev/test: set how long the running step has been going (timed steps, and to put back progress after a test).</summary>
    public void DevSetElapsed(double ms) { if (_current != null) { _startedMs = Godot.Time.GetTicksMsec() - (ulong)Math.Max(0, ms); _model.Touch(); } }

    public void SimulateRestart() { _model.Save(); _current = null; _target = null; _idling = false; _state = RunnerState.Idle; _resumePending = true; _resumeGame = null; _resumeFrames = 175; _baseline = 0; _killBaseline = 0; }

    /// <summary>After a restart: carry on with what was running. Waits until a character has been open for a moment.</summary>
    private void TryResume()
    {
        if (_ctx.CurrentGame is not Game g) { _resumeGame = null; _resumeFrames = 0; return; }
        if (!ReferenceEquals(g, _resumeGame)) { _resumeGame = g; _resumeFrames = 0; }
        if (++_resumeFrames < 180) return; // let the game finish loading and work out the time away
        _resumePending = false;
        var e = _model.Entries.FirstOrDefault(x => x.State == EntryState.Running);
        double awayMs = _model.SavedUtc == default ? 0 : Math.Max(0, (DateTime.UtcNow - _model.SavedUtc).TotalMilliseconds);
        if (e == null) { Start(); return; }
        var all = Skills.All(g);
        var t = all.FirstOrDefault(x => x.Skill == e.Skill && x.Id == e.TargetId);
        if (t == null) { e.State = EntryState.Failed; e.Note = "target not found after restart"; _model.WasRunning = false; _model.Touch(); return; }
        _ctx.Log.Info($"queue: resuming {t.Name} after restart (away {awayMs / 60000:0.0} min)");
        bool adopted = t.IsRunning();
        if (adopted) { _current = e; _target = t; State = RunnerState.Running; Status = "Resumed"; _notRunningChecks = -20; }
        else { e.State = EntryState.Pending; State = RunnerState.Running; Status = "Resuming…"; Advance(); }
        if (_current != e) { _model.Touch(); Changed?.Invoke(); return; } // it was skipped or failed while starting
        Progress = ""; Fraction = 0; _baseline = e.RunBase; _killBaseline = Skills.KillCount - e.RunKills; _deathBaseline = Skills.DeathCount;
        _xpBaseline = e.RunXpBase > 0 ? e.RunXpBase : Skills.SkillXp(g, e.Skill);
        // the time the game was closed counts for a timed entry when the game carried on with the action meanwhile
        _startedMs = Godot.Time.GetTicksMsec() - (ulong)Math.Max(0, e.RunElapsedMs + (adopted ? awayMs : 0));
        e.Note = adopted ? "resumed after restart" : "restarted after restart";
        _model.Touch(); Changed?.Invoke();
    }

    /// <summary>Safety rules. True when one tripped and the queue was paused.</summary>
    private bool CheckGuards()
    {
        if (_ctx.CurrentGame is not Game g) return false;
        bool fighting = _target?.IsCombat == true;
        if (fighting && Skills.DeathCount > _deathBaseline)
        {
            _ctx.Log.Warn("queue: the character died; pausing");
            var cur = _current; Pause(); Status = "Your character died: the queue is paused.";
            if (cur != null) cur.Note = "paused: the character died";
            Notify?.Send("Your character died", "The queue is paused" + (cur != null ? $" (was: {cur.TargetName})." : "."), true);
            _model.Touch(); Changed?.Invoke(); return true;
        }
        if (fighting && Skills.CannotAttack(g) is { Length: > 0 } cant)
        {
            _ctx.Log.Warn($"queue: cannot attack ({cant}); stopping the fight");
            var cur = _current; Pause(); Status = $"Stopped the fight: {cant}. Queue paused.";
            if (cur != null) cur.Note = "paused: " + cant;
            Notify?.Send("Fight stopped", $"{cant}: the queue is paused.", true);
            _model.Touch(); Changed?.Invoke(); return true;
        }
        foreach (var gd in _model.Guards)
        {
            if (!gd.Enabled) continue;
            string? why = null;
            switch (gd.Kind)
            {
                case GuardKind.HpBelow when fighting:
                    { var hp = Skills.PlayerHpPercent(g); if (hp is double h && h < gd.Value) why = $"HP {h:0}% is below {gd.Value}%"; break; }
                case GuardKind.FoodBelow when fighting:
                    { int n = Skills.FoodCount(g); if (n >= 0 && n < gd.Value) why = $"only {n:N0} food left (limit {gd.Value:N0})"; break; }
                case GuardKind.BagSlotsBelow:
                    {
                        int n = Skills.BankFreeSlots(g);
                        if (n < gd.Value && gd.SellJunk && _model.Junk.Count > 0 && Godot.Time.GetTicksMsec() - _junkAt > 5000)
                        {   // sell the junk list first; only stop when that did not make room
                            _junkAt = Godot.Time.GetTicksMsec();
                            var sold = Skills.SellJunk(g, _model.Junk); n = Skills.BankFreeSlots(g);
                            if (sold != "") { _ctx.Log.Info("queue: bank nearly full: " + sold); Status = "Bank nearly full: " + sold; Changed?.Invoke(); }
                        }
                        if (n < gd.Value) why = $"only {n:N0} free bank slots left (limit {gd.Value:N0})";
                        break;
                    }
                case GuardKind.AmmoBelow when fighting:
                    { int n = Skills.AmmoLeft(g); if (n >= 0 && n < gd.Value) why = $"only {n:N0} shots or casts left (limit {gd.Value:N0})"; break; }
                case GuardKind.PrayerBelow when fighting:
                    { long n = Skills.PrayerPoints(g); if (n >= 0 && n < gd.Value) why = $"only {n:N0} prayer points left (limit {gd.Value:N0})"; break; }
                case GuardKind.GoldBelow:
                    { long n = Skills.Gold(g); if (n >= 0 && n < gd.Value) why = $"only {n:N0} gold left (limit {gd.Value:N0})"; break; }
                case GuardKind.ItemBelow:
                    { int n = Skills.CountItem(g, gd.ItemId); if (n >= 0 && n < gd.Value) why = $"{gd.ItemName}: {n:N0} left (limit {gd.Value:N0})"; break; }
            }
            if (why == null) continue;
            _ctx.Log.Warn($"queue: guard tripped: {why}");
            if (gd.SkipStep && _current != null)
            {
                var sk = _current; Record(sk, _target, "Skipped", "safety: " + why); try { _target?.Stop(); } catch (Exception ex) { Diag.Swallowed("Runner.Stop", ex); }
                _current = null; _target = null;
                if (sk.IsKeep()) Reject(sk, "safety: " + why); else { sk.State = EntryState.Skipped; sk.Note = "skipped by safety rule: " + why; sk.Resume = false; }
                Status = "Skipped a step (safety rule): " + why;
                _model.Touch(); Advance(); Changed?.Invoke(); return true;
            }
            var cur = _current; Pause();
            Status = "Stopped by safety rule: " + why;
            if (cur != null) cur.Note = "safety: " + why;
            Notify?.Send("Queue paused (safety rule)", why, true);
            _model.Touch(); Changed?.Invoke(); return true;
        }
        return false;
    }

    private void Tick()
    {
        if (_current == null || _target == null)
        {
            if (!_idling) { Advance(); return; }
            if (_frames % 60 == 0 && HasWork()) Advance();   // idling: look for work once a second
            return;
        }
        if (_current.IsOff()) { try { _target.Stop(); } catch (Exception ex) { Diag.Swallowed("Runner.Stop", ex); } _current.State = EntryState.Pending; _current = null; _target = null; Advance(); return; }
        // the player (or the game) stopped our action: pause instead of fighting them
        if (!_target.IsRunning())
        {
            // the game also stops crafting the moment the last ingredient is used: if the goal was reached that is a success
            if (_notRunningChecks == 0 || _notRunningChecks >= 7)
            {
                try
                {
                    var (doneNow, doneProgress) = Evaluate(_current, _target);
                    if (doneNow)
                    {
                        Record(_current, _target, "Done", doneProgress); Complete(_current, doneProgress); Progress = doneProgress; Fraction = 1;
                        _ctx.Log.Info($"queue: finished {_target.Name} ({doneProgress}); the game stopped it as the goal was reached");
                        _current = null; _target = null; _model.Touch(); Advance(); return;
                    }
                }
                catch (Exception ex) { Diag.Swallowed("Runner.GoalReachedCheck", ex); }
            }
            if (++_notRunningChecks >= 8 && _target.Consumes)
            {
                // the game stops crafting by itself when the ingredients run out: end this entry and go on
                var e = _current!;
                Record(e, _target, e.Rule == RuleType.Forever ? "Done" : "Failed", _target.IsCombat ? "combat stopped" : "out of ingredients?");
                _current = null;
                Reject(e, _target.IsCombat ? "combat stopped (died or stopped)" : "stopped: out of ingredients?", e.Rule == RuleType.Forever);
                _ctx.Log.Info($"queue: {_target.Name} stopped by the game (ingredients?)"); _target = null; _model.Touch(); Advance(); return;
            }
            if (_notRunningChecks >= 8) { Status = "Paused: action was stopped outside the queue"; _current.State = EntryState.Pending; _current = null; _target = null; State = RunnerState.Paused; _model.Touch(); Changed?.Invoke(); }
            return;
        }
        _notRunningChecks = 0;
        LearnPace(_current, _target);
        var (met, progress) = Evaluate(_current, _target);
        Status = $"Running: {_target.Name} — {progress}"; Progress = progress; Fraction = FractionOf(_current, _target);
        if (met)
        {
            Record(_current, _target, "Done", progress); Complete(_current, progress);
            _ctx.Log.Info($"queue: finished {_target.Name} ({progress})");
            _current = null; _model.Touch(); Advance();
        }
        else { if (!CheckKeep()) Changed?.Invoke(); }
    }

    // ---- what to run: keep-stocked steps first (when one is needed), then the steps in order, then the idle action

    /// <summary>The targets of the game, cached for a while (building the list is not free and this is asked every second).</summary>
    /// <summary>The targets of the open character (cached for a few seconds).</summary>
    public List<SkillTarget> TargetsFor(Game g) => Targets(g);
    private List<SkillTarget> Targets(Game g)
    {
        ulong now = Godot.Time.GetTicksMsec();
        if (_allCache == null || !ReferenceEquals(_allGame, g) || now - _allAt > 20000) { _allCache = Skills.All(g); _allGame = g; _allAt = now; }
        return _allCache;
    }

    /// <summary>Does this keep-stocked step need doing now? Its "only if" condition holds and its own goal is not already met.</summary>
    private bool Needs(Game g, QueueEntry e, SkillTarget t)
    {
        if (!WhenMet(g, e, t, out _)) return false;
        foreach (var (rule, value, itemId, itemName) in new[] { (e.Rule, e.Value, e.ItemId, e.ItemName) }.Concat(e.Extra.Select(x => (x.Rule, x.Value, x.ItemId, x.ItemName))))
        {
            if (rule is not (RuleType.OwnAtLeast or RuleType.ItemAtLeast or RuleType.LevelReach or RuleType.Knowledge or RuleType.Nodes)) continue;   // only goals about the current state can already be met
            try { if (EvaluateGoal(rule, value, itemId, itemName, t).met) return false; } catch { return false; }
        }
        return true;
    }

    /// <summary>The first keep-stocked step (in list order) that needs doing and can run.</summary>
    private (QueueEntry e, SkillTarget t)? KeepWanted(Game g)
    {
        ulong now = Godot.Time.GetTicksMsec();
        foreach (var e in _model.Entries)
        {
            if (!e.IsKeep() || e.IsOff() || (_cooldown.TryGetValue(e, out var until) && now < until)) continue;
            var t = Targets(g).FirstOrDefault(x => x.Skill == e.Skill && x.Id == e.TargetId);
            if (t == null || t.Instant != null) continue;
            if (Needs(g, e, t)) return (e, t);
        }
        return null;
    }

    private bool HasWork() => _ctx.CurrentGame is Game g && (KeepWanted(g) != null || _model.Entries.Any(e => e.IsOrdered() && e.State == EntryState.Pending));

    /// <summary>A step is finished: ordered steps are Done, keep-stocked ones go back to waiting for the next time they are needed.</summary>
    private void Complete(QueueEntry e, string progress)
    {
        if (e.IsKeep()) { e.State = EntryState.Pending; e.Note = "topped up " + DateTime.Now.ToString("HH:mm"); }
        else { e.State = EntryState.Done; e.Note = progress; Notify?.Send("Step done", $"{e.TargetName}: {progress}", false, step: true); }
        e.Resume = false;
    }

    /// <summary>A step could not run: ordered steps fail; keep-stocked ones wait a couple of minutes and are tried again.</summary>
    private void Reject(QueueEntry e, string note, bool asDone = false)
    {
        e.Resume = false;
        if (e.IsKeep()) { e.State = EntryState.Pending; e.Note = note; _cooldown[e] = Godot.Time.GetTicksMsec() + (ulong)(_ctx.Settings.GetNumber("retry") * 60000); }
        else { e.State = asDone ? EntryState.Done : EntryState.Failed; e.Note = note; if (!asDone) Notify?.Send("Step failed", $"{e.TargetName}: {note}", true); }
    }

    /// <summary>While an ordered step runs: if a keep-stocked step needs doing, park this one (its progress is kept) and run that first.</summary>
    private bool CheckKeep()
    {
        if (_frames % 60 != 0 || _current == null || _target == null || _current.IsKeep() || _ctx.CurrentGame is not Game g) return false;
        if (KeepWanted(g) is not { } kw) return false;
        var t = kw.t;
        var parked = _current;
        parked.RunBase = _baseline; parked.RunKills = Skills.KillCount - _killBaseline; parked.RunElapsedMs = Godot.Time.GetTicksMsec() - _startedMs; parked.RunXpBase = _xpBaseline;
        parked.State = EntryState.Pending; parked.Resume = true; parked.Note = $"paused while {t.Name} tops up";
        _current = null; _target = null;
        _ctx.Log.Info($"queue: {parked.TargetName} paused for keep-stocked {t.Name}");
        Advance(); return true;
    }

    private static IEnumerable<(RuleType Rule, int Value)> Goals(QueueEntry e) => new[] { (e.Rule, e.Value) }.Concat(e.Extra.Select(g => (g.Rule, g.Value)));

    /// <summary>Record how long one item / kill takes on this target, from the run so far.</summary>
    private void LearnPace(QueueEntry e, SkillTarget t)
    {
        double elapsed = Godot.Time.GetTicksMsec() - _startedMs;
        if (elapsed < 15000) return;
        if (_xpBaseline >= 0 && _ctx.CurrentGame is Game gx) { double xp = Skills.SkillXp(gx, t.Skill) - _xpBaseline; if (xp >= 3) _pace.Learn(Pace.Key(t.Skill, t.Id, "xp"), elapsed / xp); }
        if (Goals(e).Any(g => g.Rule is RuleType.Gain or RuleType.OwnAtLeast) && t.Product != null)
        { int done = t.Count(t.Product) - _baseline; if (done >= 3) _pace.Learn(Pace.Key(t.Skill, t.Id, "item"), elapsed / done); }
        else if (t.Knowledge != null && Goals(e).Any(g => g.Rule is RuleType.Knowledge or RuleType.KnowledgeGain))
        { double done = t.Knowledge() - _baseline; if (done >= 3) _pace.Learn(Pace.Key(t.Skill, t.Id, "know"), elapsed / done); }
        else if (Goals(e).Any(g => g.Rule == RuleType.Kills))
        { int done = Skills.KillCount - _killBaseline; if (done >= 3) _pace.Learn(Pace.Key(t.Skill, t.Id, "kill"), elapsed / done); }
    }

    /// <summary>Milliseconds this entry still needs (the soonest of its goals that can be estimated), or null when unknown.</summary>
    public double? Estimate(QueueEntry e, SkillTarget? t)
    {
        if (e.State is EntryState.Done or EntryState.Skipped or EntryState.Failed) return 0;
        bool running = ReferenceEquals(e, _current);
        double elapsed = running ? Godot.Time.GetTicksMsec() - _startedMs : 0;
        double? best = null;
        void Take(double? ms) { if (ms != null && (best == null || ms < best)) best = ms; }
        foreach (var (rule, value) in Goals(e))
        {
            switch (rule)
            {
                case RuleType.Once: Take(0); break;
                case RuleType.Minutes: Take(Math.Max(0, value * 60000.0 - elapsed)); break;
                case RuleType.Gain when t?.Product != null:
                    { var r = _pace.Get(Pace.Key(t.Skill, t.Id, "item")); if (r != null) Take(Math.Max(0, value - (running ? t.Count(t.Product) - _baseline : 0)) * r); break; }
                case RuleType.OwnAtLeast when t?.Product != null:
                    { var r = _pace.Get(Pace.Key(t.Skill, t.Id, "item")); if (r != null) Take(Math.Max(0, value - t.Count(t.Product)) * r); break; }
                case RuleType.KnowledgeGain when t?.Knowledge != null:
                    { var r = _pace.Get(Pace.Key(t.Skill, t.Id, "know")); if (r != null) Take(Math.Max(0, value - (running ? t.Knowledge() - _baseline : 0)) * r); break; }
                case RuleType.Knowledge when t?.Knowledge != null:
                    { var r = _pace.Get(Pace.Key(t.Skill, t.Id, "know")); if (r != null) Take(Math.Max(0, value - t.Knowledge()) * r); break; }
                case RuleType.Kills when t != null:
                    { var r = _pace.Get(Pace.Key(t.Skill, t.Id, "kill")); if (r != null) Take(Math.Max(0, value - (running ? Skills.KillCount - _killBaseline : 0)) * r); break; }
                case RuleType.XpGain when t != null && t.Id != Skills.BestId:
                    { var r = _pace.Get(Pace.Key(t.Skill, t.Id, "xp")); if (r != null) Take(Math.Max(0, value - (running && _ctx.CurrentGame is Game gx ? Skills.SkillXp(gx, t.Skill) - _xpBaseline : 0)) * r); break; }
                case RuleType.Clock:
                    Take(Math.Max(0, (ClockTarget(e, value) - DateTime.Now).TotalMilliseconds)); break;
            }
        }
        return best;
    }

    /// <summary>0..1 for any step: done = 1; otherwise the furthest along of its goals (0 when it cannot tell).</summary>
    public double FractionFor(QueueEntry e, SkillTarget? t)
    {
        if (e.State == EntryState.Done) return 1;
        if (ReferenceEquals(e, _current) && t != null) return Fraction;
        return t == null ? 0 : FractionOf(e, t);
    }

    private double FractionOf(QueueEntry e, SkillTarget t)
    {
        bool running = ReferenceEquals(e, _current);
        double best = 0;
        foreach (var (rule, value) in Goals(e))
        {
            if (value <= 0) continue;
            double f = 0;
            try
            {
                switch (rule)
                {
                    case RuleType.OwnAtLeast when t.Product != null: f = t.Count(t.Product) / (double)value; break;
                    case RuleType.Gain when t.Product != null && running: f = (t.Count(t.Product) - _baseline) / (double)value; break;
                    case RuleType.Kills when running: f = (Skills.KillCount - _killBaseline) / (double)value; break;
                    case RuleType.LevelReach when !t.IsCombat: f = t.Level() / (double)value; break;
                    case RuleType.Knowledge when t.Knowledge != null: f = t.Knowledge() / value; break;
                    case RuleType.KnowledgeGain when t.Knowledge != null && running: f = (t.Knowledge() - _baseline) / value; break;
                    case RuleType.Nodes when t.Nodes != null: f = t.Nodes() / (double)value; break;
                    case RuleType.Minutes when running: f = (Godot.Time.GetTicksMsec() - _startedMs) / (value * 60000.0); break;
                    case RuleType.XpGain when running && _ctx.CurrentGame is Game gx: f = (Skills.SkillXp(gx, t.Skill) - _xpBaseline) / value; break;
                    case RuleType.GoldAtLeast when _ctx.CurrentGame is Game gg: f = Skills.Gold(gg) / (double)value; break;
                    case RuleType.Clock when running: { var start = DateTime.Now.AddMilliseconds(-(double)(Godot.Time.GetTicksMsec() - _startedMs)); var end = ClockTarget(e, value); f = (DateTime.Now - start).TotalMilliseconds / Math.Max(1, (end - start).TotalMilliseconds); break; }
                }
            }
            catch (Exception ex) { Diag.Swallowed("Runner.Fraction", ex); }
            best = Math.Max(best, f);
        }
        return Math.Clamp(best, 0, 1);
    }

    private (bool met, string progress) Evaluate(QueueEntry e, SkillTarget t)
    {
        var parts = new List<string>();
        var goals = new[] { (e.Rule, e.Value, e.ItemId, e.ItemName) }.Concat(e.Extra.Select(g => (g.Rule, g.Value, g.ItemId, g.ItemName)));
        foreach (var (rule, value, itemId, itemName) in goals)
        {
            var (met, progress) = EvaluateGoal(rule, value, itemId, itemName, t);
            if (met) return (true, e.Extra.Count == 0 ? progress : $"{progress} (goal reached)");
            parts.Add(progress);
        }
        return (false, string.Join("  |  ", parts));
    }

    private (bool met, string progress) EvaluateGoal(RuleType rule, int value, string itemId, string itemName, SkillTarget t)
    {
        switch (rule)
        {
            case RuleType.OwnAtLeast when t.Product != null:
                { int n = t.Count(t.Product); return (n >= value, $"{n:N0}/{value:N0}"); }
            case RuleType.Gain when t.Product != null:
                { int n = t.Count(t.Product) - _baseline; return (n >= value, $"{n:N0}/{value:N0} gained"); }
            case RuleType.ItemAtLeast:
                { int n = _ctx.CurrentGame is Game gg ? Skills.CountItem(gg, itemId) : -1; if (n < 0) throw new InvalidOperationException("unknown item"); return (n >= value, $"{n:N0}/{value:N0} {itemName}"); }
            case RuleType.Kills:
                { int n = Skills.KillCount - _killBaseline; return (n >= value, $"{n:N0}/{value:N0} kills"); }
            case RuleType.LevelReach:
                { int l = t.Level(); return (l >= value, $"level {l}/{value}"); }
            case RuleType.Knowledge when t.Knowledge != null:
                { double k = t.Knowledge(); return (k >= value, $"knowledge {k:N0}/{value:N0}"); }
            case RuleType.KnowledgeGain when t.Knowledge != null:
                { double k = t.Knowledge() - _baseline; return (k >= value, $"{k:N0}/{value:N0} knowledge gained"); }
            case RuleType.Nodes when t.Nodes != null:
                { int n = t.Nodes(); return (n >= value, $"{n}/{value} nodes"); }
            case RuleType.Minutes:
                { double m = (Godot.Time.GetTicksMsec() - _startedMs) / 60000.0; return (m >= value, $"{m:0.0}/{value} min"); }
            case RuleType.Forever:
                return (false, "until stopped");
            case RuleType.XpGain:
                { double x = _ctx.CurrentGame is Game gx ? Skills.SkillXp(gx, t.Skill) - _xpBaseline : 0; return (x >= value, $"{x:N0}/{value:N0} XP"); }
            case RuleType.GoldAtLeast:
                { long n = _ctx.CurrentGame is Game gg ? Skills.Gold(gg) : 0; return (n >= value, $"{n:N0}/{value:N0} gold"); }
            case RuleType.Clock:
                { var end = ClockTarget(null, value); return (DateTime.Now >= end, $"until {end:HH:mm}"); }
            default:
                throw new InvalidOperationException("this target has no item to count; use a level or time rule");
        }
    }

    /// <summary>"Until HH:MM": the first time the clock shows it after the step started (tomorrow when it is already past).</summary>
    private DateTime ClockTarget(QueueEntry? e, int hhmm)
    {
        int minutes = hhmm / 100 % 24 * 60 + hhmm % 100 % 60;
        bool running = e == null || ReferenceEquals(e, _current);
        var start = running && _current != null ? DateTime.Now.AddMilliseconds(-(double)(Godot.Time.GetTicksMsec() - _startedMs)) : DateTime.Now;
        var t = start.Date.AddMinutes(minutes);
        return t <= start ? t.AddDays(1) : t;
    }

    /// <summary>All of a target's side products (a fishing spot's catch) in the bank right now.</summary>
    private static int ProvidedCount(SkillTarget t)
    {
        try { return t.Provides == null ? 0 : t.Provides().Distinct().Sum(i => t.Count(i)); }
        catch (Exception ex) { Diag.Swallowed("Runner.ProvidedCount", ex); return 0; }
    }

    /// <summary>Write the run of a step to the history: time, XP and items it brought in.</summary>
    private void Record(QueueEntry e, SkillTarget? t, string outcome, string note)
    {
        if (History == null || !ReferenceEquals(e, _current) || t == null) return;
        try
        {
            double ms = Godot.Time.GetTicksMsec() - _startedMs;
            double xp = _xpBaseline >= 0 && _ctx.CurrentGame is Game g ? Skills.SkillXp(g, t.Skill) - _xpBaseline : 0;
            int items = t.Product != null ? Math.Max(0, t.Count(t.Product) - _baseline)
                : t.Provides != null && t.Knowledge == null ? Math.Max(0, ProvidedCount(t) - _baseline) : 0;
            string product = t.Product?.DisplayName.ToString() ?? (t.Provides != null ? "items" : "");
            History.Add(new HistoryItem { At = DateTime.Now, Skill = e.Skill, Target = t.Name, Outcome = outcome, Note = note, Ms = ms, Xp = Math.Max(0, xp), Items = items, Product = product });
        }
        catch (Exception ex) { Diag.Swallowed("Runner.Record", ex); }
    }

    /// <summary>Repeating groups: when every step of a round is finished, start the next round. Once per group per call, so a group of instant steps cannot spin.</summary>
    private void RepeatGroups(HashSet<string> done)
    {
        foreach (var gid in _model.Entries.Where(e => e.GroupId != "" && e.IsOrdered() && e.GroupRepeat is -1 or > 1).Select(e => e.GroupId).Distinct().ToList())
        {
            if (done.Contains(gid)) continue;
            var m = _model.Entries.Where(e => e.GroupId == gid).ToList();
            if (m.Any(e => e.State is EntryState.Pending or EntryState.Running)) continue;
            if (!m.Any(e => e.State == EntryState.Done)) continue;   // nothing could run this round: do not loop on it
            int rep = m[0].GroupRepeat, round = m[0].GroupRound + 1;
            if (rep != -1 && round >= rep) continue;
            done.Add(gid);
            foreach (var e in m) { e.GroupRound = round; e.State = EntryState.Pending; e.Note = ""; }
            _ctx.Log.Info($"queue: group {m[0].GroupName} round {round + 1}{(rep == -1 ? "" : "/" + rep)}");
        }
    }

    /// <summary>"★ Best XP/h": the unlocked target of the skill with the most XP per hour seen so far; a target never tried yet that is the
    /// highest one unlocked is tried first (higher targets usually give more), so the choice gets better as the queue learns.</summary>
    private SkillTarget? BestFor(Game g, string skill)
    {
        var c = Targets(g).Where(t => t.Skill == skill && t.Unlocked && t.Id != Skills.BestId && t.Instant == null).ToList();
        if (c.Count == 0) return null;
        double? Rate(SkillTarget t) => _pace.Get(Pace.Key(t.Skill, t.Id, "xp"));
        if (Rate(c[^1]) == null) return c[^1];
        return c.Where(t => Rate(t) != null).OrderBy(t => Rate(t)!.Value).First();
    }

    private void Advance()
    {
        if (_ctx.CurrentGame is not Game g) { Status = "Waiting for a character…"; return; }
        var repeated = new HashSet<string>();
        while (true)
        {
            _idling = false;
            RepeatGroups(repeated);
            QueueEntry? next; SkillTarget? t = null;
            if (KeepWanted(g) is { } kw) { next = kw.e; t = kw.t; }
            else next = _model.Entries.FirstOrDefault(e => e.IsOrdered() && e.State == EntryState.Pending);
            if (next == null)
            {
                try { _target?.Stop(); } catch (Exception ex) { Diag.Swallowed("Runner.Stop", ex); }
                _target = null; _current = null;
                bool keeping = _model.Entries.Any(e => e.IsKeep() && !e.IsOff());
                _waitForKeep = !keeping && _model.Entries.Any(e => e.IsKeep());   // keep-stocked groups exist but are all off: switching one on wakes the queue
                if (!keeping && !_model.Entries.Any(e => e.IsOrdered()))
                {   // nothing in the queue to run at all: that is not "the queue finished", so the idle action stays out of it
                    State = RunnerState.Idle; Status = _waitForKeep ? "Nothing to run: the keep-stocked groups are off." : "Nothing to run: the queue is empty."; Changed?.Invoke(); return;
                }
                if (keeping) { _idling = true; State = RunnerState.Running; } else State = RunnerState.Idle;
                StartIdle(g, keeping ? "Keeping stocked" : _waitForKeep ? "Nothing left to run (keep-stocked groups are off)" : "Queue finished");
                if (!keeping && _ranSomething)
                {
                    int done = _model.Entries.Count(e => e.IsOrdered() && e.State == EntryState.Done), bad = _model.Entries.Count(e => e.IsOrdered() && e.State == EntryState.Failed);
                    Notify?.Send("Queue finished", $"{done} step{(done == 1 ? "" : "s")} done" + (bad > 0 ? $", {bad} failed" : "") + (_model.Idle != null ? $". Now: {_model.Idle.TargetName}." : "."), bad > 0);
                }
                if (!keeping) _ranSomething = false;
                Changed?.Invoke(); return;
            }
            if (t == null)
            {
                t = Targets(g).FirstOrDefault(x => x.Skill == next.Skill && x.Id == next.TargetId);
                if (t == null) { next.State = EntryState.Failed; next.Note = "target not found"; continue; }
                if (t.Id == Skills.BestId)
                {
                    var best = BestFor(g, next.Skill);
                    if (best == null) { Reject(next, "nothing unlocked to pick from"); continue; }
                    t = best; _ctx.Log.Info($"queue: best XP/h for {next.Skill}: {best.Name}");
                }
                if (!WhenMet(g, next, t, out var why)) { next.State = EntryState.Skipped; next.Note = why; _ctx.Log.Info($"queue: skipped {t.Name}: {why}"); continue; }
            }
            if (t.Instant != null)
            {   // sell / equip / loadout: done right now, then on to the next entry
                (bool ok, string note) r;
                try { r = t.Instant(next); } catch (Exception ex) { _ctx.Log.Error("instant step failed", ex); r = (false, "error: " + ex.Message); }
                next.State = r.ok ? EntryState.Done : EntryState.Failed; next.Note = r.note; _ctx.Log.Info($"queue: {next.Skill} {t.Name}: {r.note}");
                continue;
            }
            if (t.IsCombat && next.Loadout != "")
            {   // per-monster loadout: stop whatever runs, swap, then check the new gear can fight
                (bool ok, string note) lr;
                try { g.ActionManager.TryStopActive(true); lr = Skills.SwapLoadout(g, next.Loadout); } catch (Exception ex) { _ctx.Log.Error("loadout swap failed", ex); lr = (false, ex.Message); }
                if (!lr.ok) { Reject(next, $"not started: loadout {next.LoadoutName}: {lr.note}"); _ctx.Log.Warn($"queue: {t.Name} not started: {next.Note}"); continue; }
                _ctx.Log.Info($"queue: switched to loadout {next.LoadoutName} for {t.Name}");
            }
            if (t.IsCombat && Skills.CannotAttack(g) is { Length: > 0 } cant) { Reject(next, "not started: " + cant); _ctx.Log.Warn($"queue: {t.Name} not started: {cant}"); continue; }
            bool started;
            try { if (t.Skill != "Wait") g.ActionManager.TryStopActive(true); started = t.Start(); } catch (Exception ex) { started = false; _ctx.Log.Error("start failed", ex); }
            if (!started) { Reject(next, "the game refused to start it (locked, level too low, or missing ingredients?)"); _ctx.Log.Warn($"queue: could not start {t.Name}"); continue; }
            _current = next; _target = t; next.State = EntryState.Running; next.Note = next.TargetId == Skills.BestId ? "picked " + t.Name : ""; _ranSomething = true;
            _deathBaseline = Skills.DeathCount; _notRunningChecks = -20;   // grace while the game spins the action up
            if (next.Resume)
            {   // it was parked for a keep-stocked step: carry on where it was
                next.Resume = false; _baseline = next.RunBase; _killBaseline = Skills.KillCount - next.RunKills; _xpBaseline = next.RunXpBase > 0 ? next.RunXpBase : Skills.SkillXp(g, t.Skill);
                _startedMs = Godot.Time.GetTicksMsec() - (ulong)Math.Max(0, next.RunElapsedMs);
            }
            else
            {
                _baseline = t.Product != null ? t.Count(t.Product) : t.Knowledge != null ? (int)t.Knowledge() : t.Provides != null ? ProvidedCount(t) : 0; _killBaseline = Skills.KillCount; _xpBaseline = Skills.SkillXp(g, t.Skill);
                _startedMs = Godot.Time.GetTicksMsec();
            }
            _ctx.Log.Info($"queue: started {t.Name} ({next.Describe(t.Product?.DisplayName.ToString())}){(next.IsKeep() ? " [keep stocked]" : "")}");
            _model.Touch(); Changed?.Invoke(); return;
        }
    }

    /// <summary>The queue has finished: start the "when the queue ends" target, if one is set.</summary>
    private void StartIdle(Game g, string label)
    {
        var idle = _model.Idle; if (idle == null) { Status = label; return; }
        var t = Skills.All(g).FirstOrDefault(x => x.Skill == idle.Skill && x.Id == idle.TargetId && x.Instant == null);
        bool ok = false;
        try { if (t != null) { g.ActionManager.TryStopActive(true); ok = t.Start(); } } catch (Exception ex) { _ctx.Log.Error("idle start failed", ex); }
        Status = ok ? $"{label} — now doing {t!.Name}" : $"{label} (could not start {idle.TargetName})";
        _ctx.Log.Info($"queue: idle action {idle.TargetName}: {(ok ? "started" : "failed")}");
    }

    private static bool WhenMet(Game g, QueueEntry e, SkillTarget t, out string why)
    {
        why = "";
        switch (e.When)
        {
            case WhenType.ProductBelow when t.Product != null: { int n = t.Count(t.Product); why = $"own {n:N0}, not below {e.WhenValue:N0}"; return n < e.WhenValue; }
            case WhenType.ProductAtLeast when t.Product != null: { int n = t.Count(t.Product); why = $"own {n:N0}, below {e.WhenValue:N0}"; return n >= e.WhenValue; }
            case WhenType.ItemBelow: { int n = Skills.CountItem(g, e.ItemId); if (n < 0) { why = "unknown item"; return false; } why = $"own {n:N0} {e.ItemName}, not below {e.WhenValue:N0}"; return n < e.WhenValue; }
            case WhenType.ItemAtLeast: { int n = Skills.CountItem(g, e.ItemId); if (n < 0) { why = "unknown item"; return false; } why = $"own {n:N0} {e.ItemName}, below {e.WhenValue:N0}"; return n >= e.WhenValue; }
            case WhenType.LevelBelow: { int l = t.Level(); why = $"level {l} is not below {e.WhenValue}"; return l < e.WhenValue; }
            case WhenType.LevelAtLeast: { int l = t.Level(); why = $"level {l} is below {e.WhenValue}"; return l >= e.WhenValue; }
            default: return true;
        }
    }

    private void Fail(string msg)
    {
        if (_current != null) { _current.State = EntryState.Failed; _current.Note = msg; }
        Status = msg; State = RunnerState.Paused; _current = null; _target = null; _model.Touch(); Changed?.Invoke();
    }
}
