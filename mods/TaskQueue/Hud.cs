using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>A small bar at the bottom of the game while the Task Queue window is closed: the running step, its progress and
/// time left, a pause/start button, and "+ Queue" which adds what the character is doing right now as a step.</summary>
internal sealed class Hud
{
    private readonly IModContext _ctx;
    private readonly QueueModel _model;
    private readonly Runner _runner;
    private readonly QueueWindow _window;
    private CanvasLayer? _layer;
    private PanelContainer _card = null!;
    private Label _name = null!, _left = null!;
    private ProgressBar _bar = null!;
    private Button _go = null!, _plus = null!;
    private int _frames;

    public Hud(IModContext ctx, QueueModel model, Runner runner, QueueWindow window)
    {
        _ctx = ctx; _model = model; _runner = runner; _window = window;
        ctx.Settings.Toggle("hud", "Mini bar in the game", "A small bar at the bottom of the game with the running step and the time left, while the Task Queue window is closed.", true);
        ctx.Frame += OnFrame;
    }

    public void Dispose() { if (_layer != null && GodotObject.IsInstanceValid(_layer)) _layer.QueueFree(); _layer = null; }

    private void Build()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        _layer = new CanvasLayer { Layer = 90 };
        var holder = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        holder.GrowHorizontal = Control.GrowDirection.Begin; holder.GrowVertical = Control.GrowDirection.Begin;
        holder.AddThemeConstantOverride("margin_right", 16); holder.AddThemeConstantOverride("margin_bottom", 16);
        _card = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(330, 0) };
        var sb = new StyleBoxFlat { BgColor = new Color(0.10f, 0.085f, 0.045f, 0.93f), BorderColor = new Color(0.55f, 0.43f, 0.18f), ContentMarginLeft = 10, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6 };
        sb.SetBorderWidthAll(1); sb.SetCornerRadiusAll(6); _card.AddThemeStyleboxOverride("panel", sb);
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore }; mid.AddThemeConstantOverride("separation", 3);
        var top = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; top.AddThemeConstantOverride("separation", 6);
        var bold = ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Bold.ttf");
        _name = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(80, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        if (bold != null) _name.AddThemeFontOverride("font", bold); _name.AddThemeFontSizeOverride("font_size", 13); _name.AddThemeColorOverride("font_color", new Color(0.95f, 0.85f, 0.55f));
        _left = new Label { MouseFilter = Control.MouseFilterEnum.Ignore }; _left.AddThemeFontSizeOverride("font_size", 12); _left.AddThemeColorOverride("font_color", new Color(0.78f, 0.74f, 0.64f));
        top.AddChild(_name); top.AddChild(_left);
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 5), MouseFilter = Control.MouseFilterEnum.Ignore };
        var fill = new StyleBoxFlat { BgColor = new Color(0.85f, 0.68f, 0.30f) }; fill.SetCornerRadiusAll(2); _bar.AddThemeStyleboxOverride("fill", fill);
        var bg = new StyleBoxFlat { BgColor = new Color(0.25f, 0.21f, 0.12f) }; bg.SetCornerRadiusAll(2); _bar.AddThemeStyleboxOverride("background", bg);
        mid.AddChild(top); mid.AddChild(_bar);
        row.AddChild(mid);
        _go = Small("❚❚", "Pause the queue"); _go.Pressed += () => { if (_runner.State == RunnerState.Running) _runner.Pause(); else _runner.Start(); };
        _plus = Small("+ Queue", "Add what your character is doing right now to the end of the queue (run for 30 minutes; change it in the window)");
        _plus.Pressed += QueueWhatIDo;
        var open = Small("☰", "Open the Task Queue (F7)"); open.Pressed += () => { if (!_window.Visible) _window.Toggle(); };
        row.AddChild(_go); row.AddChild(_plus); row.AddChild(open);
        _card.AddChild(row); holder.AddChild(_card); _layer.AddChild(holder); root.AddChild(_layer);
        _card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) _window.Toggle(); };
    }

    private Button Small(string text, string tip)
    {
        var b = new Button { Text = text, TooltipText = tip, CustomMinimumSize = new Vector2(30, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 12);
        return b;
    }

    private void OnFrame()
    {
        if (++_frames % 15 != 0) return;
        try
        {
            bool want = _ctx.Settings.GetBool("hud") && _ctx.CurrentGame is Game && !_window.Visible && (_model.Entries.Count > 0 || _runner.State != RunnerState.Idle || Doing() != null);
            if (!want) { if (_layer != null && GodotObject.IsInstanceValid(_layer)) _layer.Visible = false; return; }
            if (_layer == null || !GodotObject.IsInstanceValid(_layer)) Build();
            _layer!.Visible = true;
            var cur = _runner.Current;
            if (cur != null)
            {
                _name.Text = $"{cur.Skill}: {cur.TargetName}";
                var t = _ctx.CurrentGame is Game g ? _runner.TargetsFor(g).FirstOrDefault(x => x.Skill == cur.Skill && x.Id == cur.TargetId) : null;
                var est = _runner.Estimate(cur, t);
                _left.Text = est is double ms && ms > 0 ? $"{Pace.Format(ms)} → {DateTime.Now.AddMilliseconds(ms):HH:mm}" : _runner.Progress;
                _bar.Value = _runner.Fraction; _bar.Visible = true;
            }
            else
            {
                int waiting = _model.Entries.Count(e => e.IsOrdered() && e.State == EntryState.Pending);
                _name.Text = _runner.State == RunnerState.Paused ? "Task Queue paused" : _runner.Idling ? "Task Queue: " + _runner.Status : waiting > 0 ? $"Task Queue: {waiting} step{(waiting == 1 ? "" : "s")} waiting" : "Task Queue";
                _left.Text = ""; _bar.Visible = false;
            }
            bool running = _runner.State == RunnerState.Running;
            _go.Text = running ? "❚❚" : "▶"; _go.TooltipText = running ? "Pause the queue" : "Start the queue";
            var doing = Doing();
            _plus.Visible = doing != null && !(cur != null && doing.Skill == cur.Skill && doing.Id == cur.TargetId);
            if (doing != null) _plus.TooltipText = $"Add \"{doing.Skill}: {doing.Name}\" to the end of the queue (run for 30 minutes; change it in the window)";
        }
        catch (Exception ex) { Diag.Swallowed("Hud.Frame", ex); }
    }

    /// <summary>The game action the character is doing now (any skill or fight), or null.</summary>
    private SkillTarget? Doing()
    {
        if (_ctx.CurrentGame is not Game g) return null;
        foreach (var t in _runner.TargetsFor(g))
        {
            if (t.Instant != null || t.NeedsItem || t.Skill == "Wait" || t.Id == Skills.BestId) continue;
            bool on = false; try { on = t.IsRunning(); } catch { }
            if (!on) continue;
            // several targets share one "is started" flag per skill: only the one the game has selected counts
            if (t.IsSelected != null && !t.IsSelected()) continue;
            return t;
        }
        return null;
    }

    private void QueueWhatIDo()
    {
        var t = Doing(); if (t == null) return;
        var e = new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name, Rule = t.IsCombat ? RuleType.Kills : RuleType.Minutes, Value = t.IsCombat ? 50 : 30 };
        _model.Remember(e);
        _model.InsertAfter(null, new List<QueueEntry> { e });
        _ctx.Log.Info($"hud: queued {t.Skill}: {t.Name}");
    }
}
