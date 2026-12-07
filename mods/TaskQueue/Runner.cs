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
    private ulong _startedMs;
    private int _frames;
    private int _notRunningChecks;
    private Interrupt? _intr;
    private SkillTarget? _intrTarget;
    private ulong _intrStartedMs;
    private readonly Dictionary<Interrupt, ulong> _cooldown = new();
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
        _resumePending = model.WasRunning;
        model.BeforeSave += () =>
        {
            if (_current == null || State != RunnerState.Running) return;
            _current.RunBase = _baseline; _current.RunKills = Skills.KillCount - _killBaseline;
            _current.RunElapsedMs = Godot.Time.GetTicksMsec() - _startedMs;
        };
    }

    public void Start()
    {
        if (_ctx.CurrentGame is not Game) { Status = "Open a character first."; Changed?.Invoke(); return; }
        _ranSomethingThisLap = false; State = RunnerState.Running; Status = "Starting…"; Advance();
    }

    public QueueEntry? Current => _current;

    /// <summary>Jump to an entry: what runs is stopped, the steps before it are skipped this round, it and the ones after start afresh.</summary>
    public void RunFrom(QueueEntry entry)
    {
        if (_ctx.CurrentGame is not Game) { Status = "Open a character first."; Changed?.Invoke(); return; }
        int idx = _model.Entries.IndexOf(entry); if (idx < 0) return;
        try { _intrTarget?.Stop(); } catch { }
        try { _target?.Stop(); } catch { }
        _intr = null; _intrTarget = null; _current = null; _target = null;
        for (int i = 0; i < _model.Entries.Count; i++)
        {
            var e = _model.Entries[i];
            if (i < idx) { if (e.State is EntryState.Pending or EntryState.Running) { e.State = EntryState.Skipped; e.Note = "skipped: run from step " + (idx + 1); } }
            else { e.State = EntryState.Pending; e.Note = ""; }
        }
        _model.Touch(); Start();
    }

    public void Pause()
    {
        if (State != RunnerState.Running) return;
        State = RunnerState.Paused; Status = "Paused";
        try { _intrTarget?.Stop(); } catch { }
        _intr = null; _intrTarget = null;
        if (_current != null) _current.State = EntryState.Pending;
        try { _target?.Stop(); } catch { }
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
        try { Tick(); } catch (Exception ex) { _ctx.Log.Error("queue tick failed", ex); Fail("error: " + ex.Message); }
    }

    /// <summary>Dev only: forget the in-memory run the way a restart would (the game's action keeps going) and resume from the saved state.</summary>
    public void SimulateRestart() { _model.Save(); _current = null; _target = null; _intr = null; _intrTarget = null; _state = RunnerState.Idle; _resumePending = true; _resumeGame = null; _resumeFrames = 175; _baseline = 0; _killBaseline = 0; }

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
        // the time the game was closed counts for a timed entry when the game carried on with the action meanwhile
        _startedMs = Godot.Time.GetTicksMsec() - (ulong)Math.Max(0, e.RunElapsedMs + (adopted ? awayMs : 0));
        e.Note = adopted ? "resumed after restart" : "restarted after restart";
        _model.Touch(); Changed?.Invoke();
    }

    /// <summary>Safety rules. True when one tripped and the queue was paused.</summary>
    private bool CheckGuards()
    {
        if (_ctx.CurrentGame is not Game g) return false;
        bool fighting = _target?.IsCombat == true || _intrTarget?.IsCombat == true;
        if (fighting && Skills.DeathCount > _deathBaseline)
        {
            _ctx.Log.Warn("queue: the character died; pausing");
            var cur = _current; Pause(); Status = "Your character died: the queue is paused.";
            if (cur != null) cur.Note = "paused: the character died";
            _model.Touch(); Changed?.Invoke(); return true;
        }
        if (fighting && Skills.CannotAttack(g) is { Length: > 0 } cant)
        {
            _ctx.Log.Warn($"queue: cannot attack ({cant}); stopping the fight");
            var cur = _current; Pause(); Status = $"Stopped the fight: {cant}. Queue paused.";
            if (cur != null) cur.Note = "paused: " + cant;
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
                case GuardKind.ItemBelow:
                    { int n = Skills.CountItem(g, gd.ItemId); if (n >= 0 && n < gd.Value) why = $"{gd.ItemName}: {n:N0} left (limit {gd.Value:N0})"; break; }
            }
            if (why == null) continue;
            _ctx.Log.Warn($"queue: guard tripped: {why}");
            var cur = _current; Pause();
            Status = "Stopped by safety rule: " + why;
            if (cur != null) cur.Note = "safety: " + why;
            _model.Touch(); Changed?.Invoke(); return true;
        }
        return false;
    }

    private void Tick()
    {
        if (_current == null || _target == null) { Advance(); return; }
        if (_intr != null) { TickInterrupt(); return; }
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
                        _current.State = EntryState.Done; _current.Note = doneProgress; Progress = doneProgress; Fraction = 1;
                        _ctx.Log.Info($"queue: finished {_target.Name} ({doneProgress}); the game stopped it as the goal was reached");
                        _current = null; _target = null; _model.Touch(); Advance(); return;
                    }
                }
                catch { }
            }
            if (++_notRunningChecks >= 8 && _target.Consumes)
            {
                // the game stops crafting by itself when the ingredients run out: end this entry and go on
                var e = _current; _current = null;
                e.State = e.Rule == RuleType.Forever ? EntryState.Done : EntryState.Failed; e.Note = _target.IsCombat ? "combat stopped (died or stopped)" : "stopped: out of ingredients?";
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
            _current.State = EntryState.Done; _current.Note = progress;
            _ctx.Log.Info($"queue: finished {_target.Name} ({progress})");
            _current = null; _model.Touch(); Advance();
        }
        else { if (!CheckInterrupts()) Changed?.Invoke(); }
    }

    private bool CheckInterrupts()
    {
        if (_ctx.CurrentGame is not Game g || _current == null || _target == null) return false;
        ulong now = Godot.Time.GetTicksMsec();
        foreach (var i in _model.Interrupts)
        {
            if (!i.Enabled || (_cooldown.TryGetValue(i, out var until) && now < until)) continue;
            if (i.Skill == _target.Skill && i.TargetId == _target.Id) continue; // already doing it
            int n = Skills.CountItem(g, i.ItemId);
            if (n < 0 || n >= i.Below) continue;
            var t = Skills.All(g).FirstOrDefault(x => x.Skill == i.Skill && x.Id == i.TargetId);
            bool ok = false;
            if (t != null) { try { g.ActionManager.TryStopActive(true); ok = t.Start(); } catch (Exception ex) { _ctx.Log.Error("interrupt start failed", ex); } }
            if (!ok)
            {
                i.Note = t == null ? "target not found" : "could not start"; _cooldown[i] = now + 120000;
                _ctx.Log.Warn($"queue: interrupt '{i.Describe()}' could not start");
                ResumeCurrent(g); _model.Touch(); return true;
            }
            _intr = i; _intrTarget = t; _intrStartedMs = now; _deathBaseline = Skills.DeathCount; _notRunningChecks = -20; i.Note = "running";
            _ctx.Log.Info($"queue: interrupt: {i.Describe()} (own {n:N0})");
            Status = $"Interrupt: {t!.Name} (own {n:N0} {i.ItemName})"; _model.Touch(); return true;
        }
        return false;
    }

    private void TickInterrupt()
    {
        var i = _intr!; var t = _intrTarget!;
        if (_ctx.CurrentGame is not Game g) return;
        if (!t.IsRunning())
        {
            if (++_notRunningChecks >= 8) { _ctx.Log.Warn($"queue: interrupt target {t.Name} stopped"); EndInterrupt(g, i, "stopped early", 120000); }
            return;
        }
        int n = Skills.CountItem(g, i.ItemId);
        Status = $"Interrupt: {t.Name} — {n:N0}/{i.RefillTo:N0} {i.ItemName}";
        if (n >= i.RefillTo) { _ctx.Log.Info($"queue: interrupt done ({n:N0} {i.ItemName})"); EndInterrupt(g, i, "", 0); }
        else Changed?.Invoke();
    }

    private void EndInterrupt(Game g, Interrupt i, string note, ulong cooldownMs)
    {
        ulong now = Godot.Time.GetTicksMsec();
        i.Note = note == "" ? "last ran " + DateTime.Now.ToString("HH:mm") : note;
        if (cooldownMs > 0) _cooldown[i] = now + cooldownMs;
        _startedMs += now - _intrStartedMs; // the interrupt does not count against a timed entry
        try { _intrTarget?.Stop(); } catch { }
        _intr = null; _intrTarget = null;
        ResumeCurrent(g); _model.Touch();
    }

    /// <summary>Go back to the entry that was running before an interrupt.</summary>
    private void ResumeCurrent(Game g)
    {
        if (_current == null || _target == null) return;
        bool ok = false;
        try { g.ActionManager.TryStopActive(true); ok = _target.Start(); } catch (Exception ex) { _ctx.Log.Error("resume failed", ex); }
        _notRunningChecks = -20;
        if (!ok) Fail("could not resume " + _target.Name);
    }

    private static IEnumerable<(RuleType Rule, int Value)> Goals(QueueEntry e) => new[] { (e.Rule, e.Value) }.Concat(e.Extra.Select(g => (g.Rule, g.Value)));

    /// <summary>Record how long one item / kill takes on this target, from the run so far.</summary>
    private void LearnPace(QueueEntry e, SkillTarget t)
    {
        double elapsed = Godot.Time.GetTicksMsec() - _startedMs;
        if (elapsed < 15000) return;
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
                }
            }
            catch { }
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
            default:
                throw new InvalidOperationException("this target has no item to count; use a level or time rule");
        }
    }

    private void Advance()
    {
        if (_ctx.CurrentGame is not Game g) { Status = "Waiting for a character…"; return; }
        List<SkillTarget>? all = null;
        while (true)
        {
            var next = _model.Entries.FirstOrDefault(e => e.State == EntryState.Pending);
            if (next == null && _model.Loop && _ranSomethingThisLap)
            {
                // start another lap: everything that finished or was skipped becomes pending again
                foreach (var e in _model.Entries.Where(e => e.State is EntryState.Done or EntryState.Skipped or EntryState.Failed)) { e.State = EntryState.Pending; e.Note = ""; }
                _ranSomethingThisLap = false;
                next = _model.Entries.FirstOrDefault(e => e.State == EntryState.Pending);
            }
            if (next == null)
            {
                try { _target?.Stop(); } catch { }
                _target = null; _current = null; State = RunnerState.Idle; Status = "Queue finished";
                StartIdle(g);
                Changed?.Invoke(); return;
            }
            all ??= Skills.All(g);
            var t = all.FirstOrDefault(x => x.Skill == next.Skill && x.Id == next.TargetId);
            if (t == null) { next.State = EntryState.Failed; next.Note = "target not found"; continue; }
            if (!WhenMet(g, next, t, out var why)) { next.State = EntryState.Skipped; next.Note = why; _ctx.Log.Info($"queue: skipped {t.Name}: {why}"); continue; }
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
                if (!lr.ok) { next.State = EntryState.Failed; next.Note = $"not started: loadout {next.LoadoutName}: {lr.note}"; _ctx.Log.Warn($"queue: {t.Name} not started: {next.Note}"); continue; }
                _ctx.Log.Info($"queue: switched to loadout {next.LoadoutName} for {t.Name}");
            }
            if (t.IsCombat && Skills.CannotAttack(g) is { Length: > 0 } cant) { next.State = EntryState.Failed; next.Note = "not started: " + cant; _ctx.Log.Warn($"queue: {t.Name} not started: {cant}"); continue; }
            bool ok;
            try { g.ActionManager.TryStopActive(true); ok = t.Start(); } catch (Exception ex) { ok = false; _ctx.Log.Error("start failed", ex); }
            if (!ok) { next.State = EntryState.Failed; next.Note = "the game refused to start it (locked, level too low, or missing ingredients?)"; _ctx.Log.Warn($"queue: could not start {t.Name}"); continue; }
            _ranSomethingThisLap = true;
            _current = next; _target = t; next.State = EntryState.Running; next.Note = "";
            _baseline = t.Product != null ? t.Count(t.Product) : t.Knowledge != null ? (int)t.Knowledge() : 0; _killBaseline = Skills.KillCount; _deathBaseline = Skills.DeathCount;
            _startedMs = Godot.Time.GetTicksMsec(); _notRunningChecks = -20; // grace while the game spins the action up
            _ctx.Log.Info($"queue: started {t.Name} ({next.Describe(t.Product?.DisplayName.ToString())})");
            _model.Touch(); Changed?.Invoke(); return;
        }
    }

    /// <summary>The queue has finished: start the "when the queue ends" target, if one is set.</summary>
    private void StartIdle(Game g)
    {
        var idle = _model.Idle; if (idle == null) return;
        var t = Skills.All(g).FirstOrDefault(x => x.Skill == idle.Skill && x.Id == idle.TargetId && x.Instant == null);
        bool ok = false;
        try { if (t != null) { g.ActionManager.TryStopActive(true); ok = t.Start(); } } catch (Exception ex) { _ctx.Log.Error("idle start failed", ex); }
        Status = ok ? $"Queue finished — now doing {t!.Name}" : $"Queue finished (could not start {idle.TargetName})";
        _ctx.Log.Info($"queue: idle action {idle.TargetName}: {(ok ? "started" : "failed")}");
    }

    private bool _ranSomethingThisLap;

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
