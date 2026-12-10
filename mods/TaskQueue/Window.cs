using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window (toggle with its hotkey, header button or the Mods menu). Plain Godot controls.</summary>
internal sealed partial class QueueWindow
{
    private readonly IModContext _ctx;
    private readonly QueueModel _model;
    private readonly Runner _runner;
    private Control? _panel;
    private Label _nowName = null!, _nowDetail = null!, _totalLine = null!;
    private ProgressBar _nowBar = null!;
    private VBoxContainer _rows = null!;
    private OptionButton _loadoutPick = null!;
    private List<(string Id, string Name)> _loadouts = new();
    private OptionButton _skill = null!, _target = null!, _rule = null!, _when = null!;
    private SpinBox _whenValue = null!;
    private LineEdit _itemSearch = null!;
    private OptionButton _itemPick = null!;
    private List<(string Id, string Name)> _itemMatches = new();
    private Label _msg = null!;
    private PanelContainer _toast = null!;
    private Button _undoBtn = null!;
    private string? _undoSnap;
    private string _undoText = "", _lastToast = "";
    private ulong _toastAt;
    private MenuButton _queuesMenu = null!;
    public SavedQueues Saved { get; }
    private LineEdit _saveName = null!, _codeBox = null!;
    private VBoxContainer _savedRows = null!;
    private VBoxContainer _guardRows = null!;
    private OptionButton _guardKind = null!;
    private SpinBox _guardValue = null!;
    private SpinBox _value = null!;
    private readonly List<Goal> _pendingGoals = new();
    private Label _pendingLbl = null!;
    private Button _startPause = null!;
    private List<SkillTarget> _targets = new();
    private List<SkillTarget> _shownTargets = new();
    private List<(RuleType Rule, string Label)> _shownRules = new();
    private bool _dirty = true;
    private readonly HashSet<QueueEntry> _selected = new();
    private QueueEntry? _anchor;
    private Label _selLabel = null!, _idleLabel = null!;
    public Label? SampleLabel => _selLabel;
    private int _frames;
    // editor pane
    private const float PaneW = 390, CapW = 58;
    private const int SecAdd = 0, SecSafety = 1, SecIdle = 2, SecSaved = 3;
    private readonly List<(Button Head, Label Sum, Control Body, string Title)> _secs = new();
    private int _openSec = -1, _startSec;
    private ScrollContainer _paneScroll = null!;
    private PanelContainer _stripCard = null!;
    private readonly List<Button> _selBtns = new();
    // compact view: one line per step (remembered in window.json)
    private bool _compact;
    private Button _compactBtn = null!;
    private bool _formReady;
    private VBoxContainer _addBox = null!, _editBox = null!, _stepForm = null!, _guardForm = null!, _editValueRow = null!;
    private BoxContainer _whatBox = null!, _itemBox = null!, _loadoutBox = null!;
    private PanelContainer _ingrBox = null!, _previewBox = null!;
    private Button _ingr = null!;
    private Label _previewLbl = null!, _editName = null!, _editGoal = null!, _editInfo = null!;
    private Button _addStepBtn = null!, _editRun = null!, _moreBtn = null!;
    private Label _valueUnit = null!, _whenUnit = null!, _ruleHint = null!, _whenHint = null!;
    private VBoxContainer _moreBox = null!, _editWhenRow = null!;
    private Label _editRuleCap = null!, _editUnit = null!, _editHint = null!, _editWhenCap = null!, _editWhenUnit = null!, _editWhenHint = null!;
    private SpinBox _editWhenVal = null!;
    private Label _guardUnit = null!;
    private OptionButton _guardAct = null!;
    private BoxContainer _guardItemBox = null!;
    private OptionButton _idleSkill = null!, _idleTarget = null!; private List<SkillTarget> _idleShown = new();
    private LineEdit _gItemSearch = null!; private OptionButton _gItemPick = null!; private List<(string Id, string Name)> _gItemMatches = new();
    private SpinBox _editValue = null!;
    private QueueEntry? _editShown;
    private bool _editSync;

    private static readonly (RuleType Rule, string Label)[] Rules =
    {
        // short: they sit in a narrow drop-down after "Until"; the hint line under it spells the rule out
        (RuleType.Gain, "Gain more"), (RuleType.OwnAtLeast, "Own a total of"),
        (RuleType.ItemAtLeast, "Own (other item)"), (RuleType.Kills, "Defeat"), (RuleType.LevelReach, "Reach level"), (RuleType.KnowledgeGain, "Gain knowledge"), (RuleType.Knowledge, "Reach knowledge"), (RuleType.Nodes, "Reach minor nodes"), (RuleType.Minutes, "Run for"), (RuleType.XpGain, "Gain XP"), (RuleType.GoldAtLeast, "Have gold"), (RuleType.Clock, "Until time (HHMM)"), (RuleType.Forever, "Keep going"),
    };

    private static readonly (WhenType When, string Label)[] Whens =
    {
        // read after "Only if"
        (WhenType.Always, "Always"), (WhenType.ProductBelow, "I own fewer than"), (WhenType.ProductAtLeast, "I own at least"),
        (WhenType.ItemBelow, "Fewer than (other item)"), (WhenType.ItemAtLeast, "At least (other item)"), (WhenType.LevelBelow, "My level is below"), (WhenType.LevelAtLeast, "My level is at least"),
    };

    public QueueWindow(IModContext ctx, QueueModel model, Runner runner, SavedQueues saved)
    {
        Saved = saved;
        _ctx = ctx; _model = model; _runner = runner;
        model.Changed += () => _dirty = true;
        runner.Changed += () => { _dirty = true; };
        ctx.Frame += OnFrame;
    }

    /// <summary>Remove our nodes from the scene (called when the mod is unloaded/reloaded).</summary>
    public void Dispose()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) { _ctx.GameStyle.CloseModal(_panel); _panel.QueueFree(); }
        _panel = null;
    }

    public bool Visible => _panel != null && GodotObject.IsInstanceValid(_panel) && _ctx.GameStyle.IsModalOpen(_panel);

    public void Toggle()
    {
        Ensure();
        if (Visible) _ctx.GameStyle.CloseModal(_panel!);
        else { LoadTargets(); Rebuild(); _ctx.GameStyle.OpenModal(_panel!); ScrollToRunning(); }
    }

    private void OnFrame()
    {
        if (!Visible) return;
        HandleKeys(); PollScroll();
        if (++_frames % 10 != 0) return;
        if (_dirty) Rebuild();
        UpdateHeader(); UpdateToast();
        if (_targets.Count == 0 && _ctx.CurrentGame != null) LoadTargets();
    }

    private void LoadTargets()
    {
        _targets = _ctx.CurrentGame is Game g ? Skills.All(g) : new();
        FillTargets();
    }

    private void FillTargets()
    {
        var keep = PickedTarget()?.Id; // reopening the window must not throw away what was picked
        _target.Clear(); _shownTargets = _targets.Where(t => t.Unlocked && t.Skill == Skills.Names[Math.Max(0, _skill.Selected)]).ToList();
        foreach (var t in _shownTargets) _target.AddItem(t.Name);
        int again = keep == null ? -1 : _shownTargets.FindIndex(t => t.Id == keep);
        if (again >= 0) _target.Select(again);
        FillRules(); FillIdleTargets();
    }

    /// <summary>Item-count rules only make sense for targets that yield one item (not fishing spots).</summary>
    private void FillRules()
    {
        var t = _target.Selected >= 0 && _target.Selected < _shownTargets.Count ? _shownTargets[_target.Selected] : null;
        RuleType? keepRule = _shownRules.Count > 0 && _rule.Selected >= 0 ? PickedRule() : null;
        if (t?.Instant != null) { _shownRules = new() { (RuleType.Once, t.NeedsItem && t.Skill == "Sell" ? "sell (value = keep this many)" : "once") }; _rule.Clear(); _rule.AddItem(_shownRules[0].Label); if (_formReady) RefreshForm(); return; }
        _shownRules = Rules.Where(r => t?.Skill == "Wait" ? r.Rule is RuleType.Minutes or RuleType.Clock
            : t?.Id == Skills.BestId ? r.Rule is RuleType.LevelReach or RuleType.XpGain or RuleType.Minutes or RuleType.Clock or RuleType.Forever
            : r.Rule is RuleType.Knowledge or RuleType.Nodes or RuleType.KnowledgeGain ? t?.Knowledge != null : r.Rule == RuleType.Kills ? t?.IsCombat == true : r.Rule is RuleType.LevelReach or RuleType.XpGain ? t?.IsCombat != true
            : t?.Product != null || r.Rule is RuleType.Minutes or RuleType.Forever or RuleType.ItemAtLeast or RuleType.GoldAtLeast or RuleType.Clock).ToList();
        _rule.Clear();
        foreach (var r in _shownRules) _rule.AddItem(r.Label);
        int ri = keepRule == null ? -1 : _shownRules.FindIndex(r => r.Rule == keepRule);
        if (ri >= 0) _rule.Select(ri);
        if (_formReady) RefreshForm();
    }

    // ---- resizing: a handle in the bottom-right corner; the window is centred, so each pixel the corner moves is two pixels of size
    private const float MinW = 1000, MinH = 600;
    private Vector2 _size = new(1180, 780);   // first open; clamped to the screen
    private string SizePath => System.IO.Path.Combine(_ctx.DataDirectory, "window.json");

    private void LoadSize()
    {
        try { if (System.IO.File.Exists(SizePath)) { var a = System.Text.Json.JsonSerializer.Deserialize<float[]>(System.IO.File.ReadAllText(SizePath)); if (a is { Length: >= 2 }) _size = new(a[0], a[1]); _compact = a is { Length: >= 3 } && a[2] > 0; _startSec = a is { Length: >= 4 } ? (int)a[3] : 0; } } catch (Exception ex) { Diag.Swallowed("Window.LoadSize", ex); }
    }

    private void SaveSize() { try { System.IO.File.WriteAllText(SizePath, System.Text.Json.JsonSerializer.Serialize(new[] { _size.X, _size.Y, _compact ? 1f : 0f, Math.Max(0, _openSec) })); } catch (Exception ex) { Diag.Swallowed("Window.SaveSize", ex); } }

    /// <summary>Clamp to the minimum and to the screen, then set.</summary>
    private void ApplySize(Control holder, Vector2 want)
    {
        var vp = holder.GetViewport()?.GetVisibleRect().Size ?? new Vector2(1920, 1080);
        _size = new Vector2(Math.Clamp(want.X, MinW, Math.Max(MinW, vp.X - 40)), Math.Clamp(want.Y, MinH, Math.Max(MinH, vp.Y - 40)));
        holder.CustomMinimumSize = _size;
        holder.Size = _size;
    }

    public void SetSize(float w, float h) { Ensure(); ApplySize(_panel!, new Vector2(w, h)); SaveSize(); }
    public Vector2 CurrentSize => _size;

    private Control ResizeHandle(Control holder)
    {
        var h = new Control { CustomMinimumSize = new Vector2(20, 20), MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Fdiagsize, TooltipText = "Drag to resize" };
        var col = new Color(0.886f, 0.859f, 0.804f, 0.7f);
        h.Draw += () => { for (int i = 1; i <= 3; i++) h.DrawLine(new Vector2(20, 20 - i * 6), new Vector2(20 - i * 6, 20), col, 2f); };
        bool down = false;
        h.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb) { down = mb.Pressed; if (!down) SaveSize(); }
            else if (ev is InputEventMouseMotion mm && down) ApplySize(holder, _size + mm.Relative * 2f);
        };
        return h;
    }

    private static readonly Color Cream = new(0.886f, 0.859f, 0.804f);

    private static Font? GameFont(string weight) => ResourceLoader.Load<Font>($"res://Assets/Fonts/Default/Static/Default_{weight}.ttf");

    /// <summary>The game's text style (it sets Medium, cream text on its labels itself, so a window outside its scenes would otherwise get Godot's plain Regular white).</summary>
    private static Theme GameTheme()
    {
        var t = new Theme();
        var medium = GameFont("Medium");
        if (medium != null) { t.DefaultFont = medium; t.SetFont("font", "Label", medium); t.SetFont("font", "Button", medium); t.SetFont("font", "LineEdit", medium); t.SetFont("font", "OptionButton", medium); }
        t.DefaultFontSize = 14;
        t.SetColor("font_color", "Label", Cream);
        foreach (var ty in new[] { "Button", "OptionButton" })
        {
            t.SetColor("font_color", ty, Cream); t.SetColor("font_hover_color", ty, Colors.White); t.SetColor("font_pressed_color", ty, Colors.White);
            t.SetColor("font_focus_color", ty, Cream); t.SetColor("font_hover_pressed_color", ty, Colors.White);
        }
        t.SetColor("font_color", "LineEdit", Cream);
        return t;
    }
}
