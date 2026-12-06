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
    private int _baseline, _killBaseline;
    private ulong _startedMs;
    private int _frames;
    private int _notRunningChecks;
    private Interrupt? _intr;
    private SkillTarget? _intrTarget;
    private ulong _intrStartedMs;
    private readonly Dictionary<Interrupt, ulong> _cooldown = new();

    public RunnerState State { get; private set; } = RunnerState.Idle;
    public string Status { get; private set; } = "Idle";
    public event Action? Changed;

    public Runner(IModContext ctx, QueueModel model) { _ctx = ctx; _model = model; ctx.Frame += OnFrame; Skills.Log = ctx.Log.Info; }

    public void Start()
    {
        if (_ctx.CurrentGame is not Game) { Status = "Open a character first."; Changed?.Invoke(); return; }
        _ranSomethingThisLap = false; State = RunnerState.Running; Status = "Starting…"; Advance();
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
        if (State != RunnerState.Running || ++_frames % 12 != 0) return;
        try { Tick(); } catch (Exception ex) { _ctx.Log.Error("queue tick failed", ex); Fail("error: " + ex.Message); }
    }

    private void Tick()
    {
        if (_current == null || _target == null) { Advance(); return; }
        if (_intr != null) { TickInterrupt(); return; }
        // the player (or the game) stopped our action: pause instead of fighting them
        if (!_target.IsRunning())
        {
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
        var (met, progress) = Evaluate(_current, _target);
        Status = $"Running: {_target.Name} — {progress}";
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
            _intr = i; _intrTarget = t; _intrStartedMs = now; _notRunningChecks = -20; i.Note = "running";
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

    private (bool met, string progress) Evaluate(QueueEntry e, SkillTarget t)
    {
        switch (e.Rule)
        {
            case RuleType.OwnAtLeast when t.Product != null:
                { int n = t.Count(t.Product); return (n >= e.Value, $"{n:N0}/{e.Value:N0}"); }
            case RuleType.Gain when t.Product != null:
                { int n = t.Count(t.Product) - _baseline; return (n >= e.Value, $"{n:N0}/{e.Value:N0} gained"); }
            case RuleType.ItemAtLeast:
                { int n = _ctx.CurrentGame is Game gg ? Skills.CountItem(gg, e.ItemId) : -1; if (n < 0) throw new InvalidOperationException("unknown item"); return (n >= e.Value, $"{n:N0}/{e.Value:N0} {e.ItemName}"); }
            case RuleType.Kills:
                { int n = Skills.KillCount - _killBaseline; return (n >= e.Value, $"{n:N0}/{e.Value:N0} kills"); }
            case RuleType.LevelReach:
                { int l = t.Level(); return (l >= e.Value, $"level {l}/{e.Value}"); }
            case RuleType.Minutes:
                { double m = (Godot.Time.GetTicksMsec() - _startedMs) / 60000.0; return (m >= e.Value, $"{m:0.0}/{e.Value} min"); }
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
                _target = null; _current = null; State = RunnerState.Idle; Status = "Queue finished"; Changed?.Invoke(); return;
            }
            all ??= Skills.All(g);
            var t = all.FirstOrDefault(x => x.Skill == next.Skill && x.Id == next.TargetId);
            if (t == null) { next.State = EntryState.Failed; next.Note = "target not found"; continue; }
            if (!WhenMet(g, next, t, out var why)) { next.State = EntryState.Skipped; next.Note = why; _ctx.Log.Info($"queue: skipped {t.Name}: {why}"); continue; }
            bool ok;
            try { g.ActionManager.TryStopActive(true); ok = t.Start(); } catch (Exception ex) { ok = false; _ctx.Log.Error("start failed", ex); }
            if (!ok) { next.State = EntryState.Failed; next.Note = "the game refused to start it (locked, level too low, or missing ingredients?)"; _ctx.Log.Warn($"queue: could not start {t.Name}"); continue; }
            _ranSomethingThisLap = true;
            _current = next; _target = t; next.State = EntryState.Running; next.Note = "";
            _baseline = t.Product != null ? t.Count(t.Product) : 0; _killBaseline = Skills.KillCount;
            _startedMs = Godot.Time.GetTicksMsec(); _notRunningChecks = -20; // grace while the game spins the action up
            _ctx.Log.Info($"queue: started {t.Name} ({next.Describe(t.Product?.DisplayName.ToString())})");
            _model.Touch(); Changed?.Invoke(); return;
        }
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
