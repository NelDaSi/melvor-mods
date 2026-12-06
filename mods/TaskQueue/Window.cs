using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window (toggle with its hotkey). Plain Godot controls.</summary>
internal sealed class QueueWindow
{
    private readonly IModContext _ctx;
    private readonly QueueModel _model;
    private readonly Runner _runner;
    private CanvasLayer? _layer;
    private Label _status = null!;
    private VBoxContainer _rows = null!;
    private OptionButton _skill = null!, _target = null!, _rule = null!;
    private SpinBox _value = null!;
    private Button _startPause = null!;
    private List<SkillTarget> _targets = new();
    private List<SkillTarget> _shownTargets = new();
    private bool _dirty = true;
    private int _frames;

    private static readonly (RuleType Rule, string Label)[] Rules =
    {
        (RuleType.Gain, "gain N of its item"), (RuleType.OwnAtLeast, "until you own N of its item"),
        (RuleType.LevelReach, "until skill level N"), (RuleType.Minutes, "for N minutes"), (RuleType.Forever, "until stopped"),
    };

    public QueueWindow(IModContext ctx, QueueModel model, Runner runner)
    {
        _ctx = ctx; _model = model; _runner = runner;
        model.Changed += () => _dirty = true;
        runner.Changed += () => { _dirty = true; };
        ctx.Frame += OnFrame;
    }

    public bool Visible => _layer is { Visible: true };

    public void Toggle()
    {
        Ensure();
        _layer!.Visible = !_layer.Visible;
        if (_layer.Visible) { LoadTargets(); Rebuild(); }
    }

    private void OnFrame()
    {
        if (!Visible || ++_frames % 10 != 0) return;
        if (_dirty) Rebuild();
        _status.Text = $"Status: {_runner.Status}";
        _startPause.Text = _runner.State == RunnerState.Running ? "Pause" : "Start";
        if (_targets.Count == 0 && _ctx.CurrentGame != null) LoadTargets();
    }

    private void LoadTargets()
    {
        _targets = _ctx.CurrentGame is Game g ? Skills.All(g) : new();
        FillTargets();
    }

    private void FillTargets()
    {
        _target.Clear(); _shownTargets = _targets.Where(t => t.Skill == Skills.Names[Math.Max(0, _skill.Selected)]).ToList();
        foreach (var t in _shownTargets) _target.AddItem(t.Name);
    }

    private void Ensure()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) return;
        _layer = new CanvasLayer { Layer = 90, Visible = false, Name = "TaskQueueWindow" };
        var panel = new PanelContainer { Position = new Vector2(60, 70), CustomMinimumSize = new Vector2(640, 0) };
        var margin = new MarginContainer();
        foreach (var s in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{s}", 12);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 8);

        var head = new HBoxContainer();
        var title = new Label { Text = "Task Queue", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 22);
        var close = new Button { Text = "✕" }; close.Pressed += Toggle;
        head.AddChild(title); head.AddChild(close); box.AddChild(head);

        _status = new Label { Text = "Status: Idle" }; box.AddChild(_status);

        var ctl = new HBoxContainer();
        _startPause = new Button { Text = "Start" };
        _startPause.Pressed += () => { if (_runner.State == RunnerState.Running) _runner.Pause(); else { PrepareRestart(); _runner.Start(); } };
        var reset = new Button { Text = "Reset all" }; reset.Pressed += () => _model.ResetAll();
        var clear = new Button { Text = "Clear finished" }; clear.Pressed += () => _model.ClearFinished();
        ctl.AddChild(_startPause); ctl.AddChild(reset); ctl.AddChild(clear); box.AddChild(ctl);

        box.AddChild(new HSeparator());
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 240), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _rows.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_rows); box.AddChild(scroll);

        box.AddChild(new HSeparator());
        box.AddChild(new Label { Text = "Add to queue" });
        var f1 = new HBoxContainer();
        _skill = new OptionButton(); foreach (var n in Skills.Names) _skill.AddItem(n);
        _skill.ItemSelected += _ => FillTargets();
        _target = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(260, 0) };
        f1.AddChild(_skill); f1.AddChild(_target); box.AddChild(f1);
        var f2 = new HBoxContainer();
        _rule = new OptionButton(); foreach (var r in Rules) _rule.AddItem(r.Label);
        _value = new SpinBox { MinValue = 1, MaxValue = 100000000, Value = 100, Step = 1, CustomMinimumSize = new Vector2(120, 0) };
        var add = new Button { Text = "Add" }; add.Pressed += AddEntry;
        f2.AddChild(_rule); f2.AddChild(_value); f2.AddChild(add); box.AddChild(f2);

        margin.AddChild(box); panel.AddChild(margin); _layer.AddChild(panel);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_layer);
    }

    private void PrepareRestart()
    {
        // restarting after a pause/finish: anything not Done runs again
        foreach (var e in _model.Entries.Where(e => e.State is EntryState.Failed)) e.State = EntryState.Pending;
        _model.Touch();
    }

    private void AddEntry()
    {
        if (_target.Selected < 0 || _target.Selected >= _shownTargets.Count) return;
        var t = _shownTargets[_target.Selected];
        var rule = Rules[Math.Max(0, _rule.Selected)].Rule;
        _model.Add(new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name, Rule = rule, Value = (int)_value.Value });
    }

    private void Rebuild()
    {
        _dirty = false;
        foreach (var c in _rows.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        if (_model.Entries.Count == 0) _rows.AddChild(new Label { Text = "Queue is empty. Add something below." });
        int n = 0;
        foreach (var e in _model.Entries.ToList())
        {
            n++;
            var entry = e;
            var product = _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId)?.Product?.DisplayName.ToString();
            var row = new HBoxContainer();
            var icon = e.State switch { EntryState.Running => "▶", EntryState.Done => "✔", EntryState.Failed => "✖", _ => "•" };
            var text = new Label { Text = $"{n}. {icon} {e.Skill}: {e.TargetName} — {e.Describe(product)}{(e.Note != "" ? $"  [{e.Note}]" : "")}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(400, 0) };
            if (e.State == EntryState.Running) text.AddThemeColorOverride("font_color", new Color(0.5f, 1f, 0.5f));
            if (e.State == EntryState.Failed) text.AddThemeColorOverride("font_color", new Color(1f, 0.5f, 0.4f));
            var up = new Button { Text = "▲" }; up.Pressed += () => _model.Move(entry, -1);
            var down = new Button { Text = "▼" }; down.Pressed += () => _model.Move(entry, 1);
            var del = new Button { Text = "✕" }; del.Pressed += () => _model.Remove(entry);
            row.AddChild(text); row.AddChild(up); row.AddChild(down); row.AddChild(del);
            _rows.AddChild(row);
        }
    }
}
