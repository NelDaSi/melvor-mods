using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window (toggle with its hotkey, header button or the Mods menu). Plain Godot controls.</summary>
internal sealed class QueueWindow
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
    private HBoxContainer _footer = null!;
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
    private const float PaneW = 380;
    private bool _formReady;
    private VBoxContainer _addBox = null!, _editBox = null!, _whatBox = null!, _itemBox = null!, _loadoutBox = null!, _stepForm = null!, _guardForm = null!, _editValueRow = null!;
    private PanelContainer _ingrBox = null!, _previewBox = null!;
    private Button _ingr = null!;
    private Label _previewLbl = null!, _editTitle = null!, _editName = null!, _editGoal = null!, _editInfo = null!;
    private Button _addStepBtn = null!, _editRun = null!, _moreBtn = null!;
    private Label _valueUnit = null!, _whenUnit = null!, _ruleHint = null!, _whenHint = null!;
    private VBoxContainer _moreBox = null!, _editWhenRow = null!;
    private Label _editRuleCap = null!, _editUnit = null!, _editHint = null!, _editWhenCap = null!, _editWhenUnit = null!, _editWhenHint = null!;
    private SpinBox _editWhenVal = null!;
    private Label _guardUnit = null!;
    private OptionButton _guardAct = null!;
    private VBoxContainer _guardItemBox = null!;
    private OptionButton _idleSkill = null!, _idleTarget = null!; private List<SkillTarget> _idleShown = new();
    private LineEdit _gItemSearch = null!; private OptionButton _gItemPick = null!; private List<(string Id, string Name)> _gItemMatches = new();
    private SpinBox _editValue = null!;
    private QueueEntry? _editShown;
    private bool _editSync;

    private static readonly (RuleType Rule, string Label)[] Rules =
    {
        (RuleType.Gain, "Gain more (from now on)"), (RuleType.OwnAtLeast, "Reach a total of"),
        (RuleType.ItemAtLeast, "Reach a total of (another item)"), (RuleType.Kills, "Defeat"), (RuleType.LevelReach, "Reach skill level"), (RuleType.KnowledgeGain, "Gain more knowledge"), (RuleType.Knowledge, "Reach constellation knowledge"), (RuleType.Nodes, "Reach minor nodes available"), (RuleType.Minutes, "Run for"), (RuleType.Forever, "Keep going (until I stop it)"),
    };

    private static readonly (WhenType When, string Label)[] Whens =
    {
        (WhenType.Always, "Always run it"), (WhenType.ProductBelow, "Only if I own fewer than"), (WhenType.ProductAtLeast, "Only if I own at least"),
        (WhenType.ItemBelow, "Only if I own fewer than (another item)"), (WhenType.ItemAtLeast, "Only if I own at least (another item)"), (WhenType.LevelBelow, "Only if my skill level is below"), (WhenType.LevelAtLeast, "Only if my skill level is at least"),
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
        else { LoadTargets(); Rebuild(); _ctx.GameStyle.OpenModal(_panel!); }
    }

    private void OnFrame()
    {
        if (!Visible || ++_frames % 10 != 0) return;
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
        _shownRules = Rules.Where(r => r.Rule is RuleType.Knowledge or RuleType.Nodes or RuleType.KnowledgeGain ? t?.Knowledge != null : r.Rule == RuleType.Kills ? t?.IsCombat == true : r.Rule == RuleType.LevelReach ? t?.IsCombat != true : t?.Product != null || r.Rule is RuleType.Minutes or RuleType.Forever or RuleType.ItemAtLeast).ToList();
        _rule.Clear();
        foreach (var r in _shownRules) _rule.AddItem(r.Label);
        int ri = keepRule == null ? -1 : _shownRules.FindIndex(r => r.Rule == keepRule);
        if (ri >= 0) _rule.Select(ri);
        if (_formReady) RefreshForm();
    }

    // ---- resizing: a handle in the bottom-right corner; the window is centred, so each pixel the corner moves is two pixels of size
    private const float MinW = 1000, MinH = 600;
    private Vector2 _size = new(MinW, MinH);
    private string SizePath => System.IO.Path.Combine(_ctx.DataDirectory, "window.json");

    private void LoadSize()
    {
        try { if (System.IO.File.Exists(SizePath)) { var a = System.Text.Json.JsonSerializer.Deserialize<float[]>(System.IO.File.ReadAllText(SizePath)); if (a is { Length: 2 }) _size = new(a[0], a[1]); } } catch (Exception ex) { Diag.Swallowed("Window.LoadSize", ex); }
    }

    private void SaveSize() { try { System.IO.File.WriteAllText(SizePath, System.Text.Json.JsonSerializer.Serialize(new[] { _size.X, _size.Y })); } catch (Exception ex) { Diag.Swallowed("Window.SaveSize", ex); } }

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

    private void Ensure()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) return;
        LoadSize();
        var gs = _ctx.GameStyle;
        var holder = _panel = new VBoxContainer { CustomMinimumSize = new Vector2(MinW, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        holder.Theme = GameTheme();
        holder.AddThemeConstantOverride("separation", -18); // the ribbon overlaps the panel's top edge
        var back = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        back.AddThemeStyleboxOverride("panel", gs.Backing());
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", gs.Panel());
        var margin = new MarginContainer();
        foreach (var s in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{s}", 18);
        margin.AddThemeConstantOverride("margin_top", 24);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 8);

        var ribbon = gs.Ribbon("Task Queue");
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(ribbon);
        holder.AddChild(ribbonRow);
        var head = new HBoxContainer();
        var close = gs.CloseButton(); close.Pressed += Toggle;
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); head.AddChild(close); box.AddChild(head);

        // ---- header: what is running now, the one big button, repeat, and the rare actions
        var strip = new HBoxContainer(); strip.AddThemeConstantOverride("separation", 14);
        _startPause = gs.Button(new Button { Text = "Start", CustomMinimumSize = new Vector2(116, 56) });
        var bold17 = GameFont("Bold"); if (bold17 != null) _startPause.AddThemeFontOverride("font", bold17); _startPause.AddThemeFontSizeOverride("font_size", 18);
        _startPause.Pressed += () => { if (_runner.State == RunnerState.Running) _runner.Pause(); else { PrepareRestart(); _runner.Start(); } };
        strip.AddChild(_startPause);
        var nowBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; nowBox.AddThemeConstantOverride("separation", 5);
        var nowTop = new HBoxContainer(); nowTop.AddThemeConstantOverride("separation", 10);
        var nowTag = new Label { Text = "NOW" }; nowTag.AddThemeFontSizeOverride("font_size", 11); nowTag.AddThemeColorOverride("font_color", Muted);
        _nowName = new Label { Text = "Nothing running", ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        if (bold17 != null) _nowName.AddThemeFontOverride("font", bold17); _nowName.AddThemeFontSizeOverride("font_size", 17);
        _nowDetail = new Label { HorizontalAlignment = HorizontalAlignment.Right }; _nowDetail.AddThemeColorOverride("font_color", Muted);
        nowTop.AddChild(nowTag); nowTop.AddChild(_nowName); nowTop.AddChild(_nowDetail);
        _nowBar = Bar(10);
        _totalLine = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) }; _totalLine.AddThemeColorOverride("font_color", Muted); _totalLine.AddThemeFontSizeOverride("font_size", 13);
        nowBox.AddChild(nowTop); nowBox.AddChild(_nowBar); nowBox.AddChild(_totalLine);
        strip.AddChild(nowBox);
        var more = gs.Button(new MenuButton { Text = "⋯", CustomMinimumSize = new Vector2(40, 40), TooltipText = "More actions" });
        var pop = more.GetPopup(); pop.AddItem("Reset all steps", 0); pop.AddItem("Clear finished steps", 1);
        pop.IdPressed += id => { var snap = _model.SnapshotFile(); if (id == 0) { _model.ResetAll(); ShowToast("All steps reset to waiting.", snap); } else { _model.ClearFinished(); ShowToast("Finished steps cleared.", snap); } };
        _queuesMenu = gs.Button(new MenuButton { Text = "Queues ▾", CustomMinimumSize = new Vector2(0, 40), TooltipText = "Load a saved queue (the current one can be brought back with Undo)" });
        var qpop = _queuesMenu.GetPopup();
        qpop.AboutToPopup += () =>
        {
            qpop.Clear(); int i = 0;
            foreach (var nm in Saved.Names) qpop.AddItem("Load: " + nm, 100 + i++);
            if (i > 0) qpop.AddSeparator();
            qpop.AddItem("Save the current queue…", 1); qpop.AddItem("Manage saved queues", 2);
        };
        qpop.IdPressed += id =>
        {
            if (id >= 100) { var names = Saved.Names.ToList(); int k = (int)id - 100; if (k < names.Count) LoadSavedNamed(names[k]); }
            else { ShowTab(2); if (id == 1) _saveName.GrabFocus(); }
        };
        var right = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; right.AddThemeConstantOverride("separation", 6);
        var rightRow = new HBoxContainer(); rightRow.AddThemeConstantOverride("separation", 6); rightRow.AddChild(_queuesMenu); rightRow.AddChild(more);
        right.AddChild(rightRow); strip.AddChild(right);
        var stripCard = Card(strip); stripCard.AddThemeStyleboxOverride("panel", StripStyle()); box.AddChild(stripCard);

        // ---- tabs
        var tabBar = new HBoxContainer(); tabBar.AddThemeConstantOverride("separation", 4);
        var group = new ButtonGroup();
        _pages = new List<Control>(); _tabs = new List<Button>();
        VBoxContainer Page(string title)
        {
            var page = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill }; page.AddThemeConstantOverride("separation", 8);
            var tab = gs.Button(new Button { Text = title, ToggleMode = true, ButtonGroup = group, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            int idx = _pages.Count;
            tab.Pressed += () => ShowTab(idx);
            tabBar.AddChild(tab); _tabs.Add(tab); _pages.Add(page);
            return page;
        }
        var queuePage = Page("Queue"); var rulesPage = Page("Rules"); var savedPage = Page("Saved");
        box.AddChild(tabBar);
        var pageHost = new MarginContainer { CustomMinimumSize = new Vector2(0, 400), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        foreach (var pg in _pages) pageHost.AddChild(pg);
        box.AddChild(pageHost);

        // Queue tab: the steps
        var sel = new HBoxContainer(); sel.AddThemeConstantOverride("separation", 4);
        _selLabel = new Label { Text = "Click a step to select (Ctrl/Shift for several)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
        Button SelBtn(string text, Action act) { var b = gs.Button(new Button { Text = text }); b.Pressed += act; sel.AddChild(b); return b; }
        sel.AddChild(_selLabel);
        SelBtn("All", () => { _selected.Clear(); foreach (var e in _model.Entries) _selected.Add(e); Rebuild(); });
        SelBtn("▲", () => { _model.MoveMany(_selected, -1); });
        SelBtn("▼", () => { _model.MoveMany(_selected, 1); });
        SelBtn("Group", () => { if (_selected.Count > 0) { var snap = _model.SnapshotFile(); _model.Group(_selected); ShowToast("Grouped. Rename it on its header.", snap); } }).TooltipText = "Put the selected steps together in a group you can fold";
        SelBtn("Duplicate", () => { var snap = _model.SnapshotFile(); var c = _model.Duplicate(_selected); _selected.Clear(); foreach (var e in c) _selected.Add(e); Rebuild(); if (c.Count > 0) ShowToast($"Duplicated {c.Count} step{(c.Count == 1 ? "" : "s")}.", snap); });
        SelBtn("Copy", CopySteps);
        SelBtn("Paste", PasteSteps);
        SelBtn("Remove", () => RemoveSelected());
        // the queue on the left, the editor pane (add a step / edit the selected one) on the right
        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; split.AddThemeConstantOverride("separation", 12);
        var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; left.AddThemeConstantOverride("separation", 6);
        left.AddChild(sel);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _rows.AddThemeConstantOverride("separation", 5);
        _scroll = scroll; scroll.AddChild(_rows); left.AddChild(scroll);
        split.AddChild(left);

        var pane = new PanelContainer { CustomMinimumSize = new Vector2(PaneW, 0), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var paneStyle = StripStyle(); paneStyle.ContentMarginLeft = 14; paneStyle.ContentMarginRight = 10; paneStyle.ContentMarginTop = 12; paneStyle.ContentMarginBottom = 12;
        pane.AddThemeStyleboxOverride("panel", paneStyle);
        var paneScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var paneBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; paneBox.AddThemeConstantOverride("separation", 10);
        paneScroll.AddChild(paneBox); pane.AddChild(paneScroll); split.AddChild(pane);
        queuePage.AddChild(split);

        Label Hint(string text = "") { var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; l.AddThemeColorOverride("font_color", Muted); l.AddThemeFontSizeOverride("font_size", 12); return l; }
        Label Cap(string text) { var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; l.AddThemeColorOverride("font_color", Muted); l.AddThemeFontSizeOverride("font_size", 12); return l; }
        OptionButton Drop(OptionButton o) { o.ClipText = true; o.FitToLongestItem = false; o.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; o.CustomMinimumSize = new Vector2(60, 0); return gs.Button(o); }
        SpinBox Spin(double min, double val, float w = 110) => new SpinBox { MinValue = min, MaxValue = 100000000, Value = val, Step = 1, CustomMinimumSize = new Vector2(w, 0) };

        // ---- add mode
        _addBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _addBox.AddThemeConstantOverride("separation", 10);
        _addBox.AddChild(Section("Add a step"));
        _whatBox = new VBoxContainer(); _whatBox.AddThemeConstantOverride("separation", 4);
        _whatBox.AddChild(Cap("1.  What should it do?"));
        _skill = Drop(new OptionButton()); foreach (var n in Skills.Names) _skill.AddItem(n);
        _skill.ItemSelected += _ => FillTargets();
        _target = Drop(new OptionButton());
        _target.ItemSelected += _ => { _pendingGoals.Clear(); ShowPending(); FillRules(); if (_loadoutPick != null) FillLoadouts(); RefreshForm(); };
        _whatBox.AddChild(_skill); _whatBox.AddChild(_target);
        _addBox.AddChild(_whatBox);

        _itemBox = new VBoxContainer(); _itemBox.AddThemeConstantOverride("separation", 4);
        _itemBox.AddChild(Cap("Item (search any item)"));
        _itemSearch = new LineEdit { PlaceholderText = "type at least 2 letters…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        _itemSearch.TextChanged += t => { FillItems(t); RefreshForm(); };
        _itemPick = Drop(new OptionButton()); _itemPick.ItemSelected += _ => RefreshForm();
        _itemBox.AddChild(_itemSearch); _itemBox.AddChild(_itemPick);
        _addBox.AddChild(_itemBox);

        _loadoutBox = new VBoxContainer(); _loadoutBox.AddThemeConstantOverride("separation", 4);
        _loadoutBox.AddChild(Cap("Loadout (fights)"));
        _loadoutPick = Drop(new OptionButton()); _loadoutBox.AddChild(_loadoutPick);
        _addBox.AddChild(_loadoutBox);
        FillLoadouts();

        // step form
        _stepForm = new VBoxContainer(); _stepForm.AddThemeConstantOverride("separation", 10);
        var untilBox = new VBoxContainer(); untilBox.AddThemeConstantOverride("separation", 4);
        untilBox.AddChild(Cap("2.  How much?"));
        _rule = Drop(new OptionButton()); _rule.ItemSelected += _ => RefreshForm();
        _value = Spin(0, 100); _value.ValueChanged += _ => RefreshForm();
        _valueUnit = new Label { VerticalAlignment = VerticalAlignment.Center };
        var valRow = new HBoxContainer(); valRow.AddThemeConstantOverride("separation", 8); valRow.AddChild(_value); valRow.AddChild(_valueUnit);
        _ruleHint = Hint();
        untilBox.AddChild(_rule); untilBox.AddChild(valRow); untilBox.AddChild(_ruleHint);
        _stepForm.AddChild(untilBox);

        var onlyBox = new VBoxContainer(); onlyBox.AddThemeConstantOverride("separation", 4);
        onlyBox.AddChild(Cap("3.  Only when…  (optional)"));
        _when = Drop(new OptionButton()); foreach (var w in Whens) _when.AddItem(w.Label);
        _when.ItemSelected += _ => RefreshForm();
        _whenValue = Spin(1, 100); _whenValue.ValueChanged += _ => RefreshForm();
        _whenUnit = new Label { VerticalAlignment = VerticalAlignment.Center };
        var whenRow = new HBoxContainer(); whenRow.AddThemeConstantOverride("separation", 8); whenRow.AddChild(_whenValue); whenRow.AddChild(_whenUnit);
        _whenHint = Hint();
        onlyBox.AddChild(_when); onlyBox.AddChild(whenRow); onlyBox.AddChild(_whenHint); _stepForm.AddChild(onlyBox);

        // more options: a second way for the step to end
        var orBtn = gs.Button(new Button { Text = "Save this goal, then pick another" }); orBtn.Pressed += AddOrGoal;
        var orClr = gs.Button(new Button { Text = "Clear saved goals" }); orClr.Pressed += () => { _pendingGoals.Clear(); ShowPending(); RefreshForm(); };
        _moreBox = new VBoxContainer(); _moreBox.AddThemeConstantOverride("separation", 4); _moreBox.Visible = false;
        _moreBox.AddChild(Hint("The step ends at whichever goal is reached first. Set a goal in step 2, press the first button, pick the next goal in step 2, then press Add."));
        _moreBox.AddChild(orBtn); _moreBox.AddChild(orClr);
        _pendingLbl = new Label { Modulate = new Color(0.8f, 0.9f, 1f), AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false, CustomMinimumSize = new Vector2(60, 0) };
        _moreBox.AddChild(_pendingLbl);
        _moreBtn = gs.Button(new Button { Text = "More options ▸", Flat = true, Alignment = HorizontalAlignment.Left });
        _moreBtn.Pressed += () => { _moreBox.Visible = !_moreBox.Visible; _moreBtn.Text = _moreBox.Visible ? "More options ▾" : "More options ▸"; };
        _stepForm.AddChild(_moreBtn); _stepForm.AddChild(_moreBox);

        _ingrBox = new PanelContainer(); _ingrBox.AddThemeStyleboxOverride("panel", Round(new Color(0.09f, 0.08f, 0.06f), new Color(0.30f, 0.27f, 0.20f), 6, 8));
        var ingrRow = new HBoxContainer(); ingrRow.AddThemeConstantOverride("separation", 10);
        _ingr = gs.Button(new Button { ToggleMode = true, ButtonPressed = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34) });
        void ShowIngr() { _ingr.Text = _ingr.ButtonPressed ? "Make the ingredients first: yes" : "Make the ingredients first: no (I have them)"; _ingr.Modulate = _ingr.ButtonPressed ? new Color(0.6f, 1f, 0.6f) : Colors.White; }
        ShowIngr();
        _ingr.Toggled += _ => { ShowIngr(); RefreshForm(); };
        ingrRow.AddChild(_ingr); _ingrBox.AddChild(ingrRow);
        _stepForm.AddChild(_ingrBox);

        _previewBox = new PanelContainer(); _previewBox.AddThemeStyleboxOverride("panel", Round(new Color(0.09f, 0.08f, 0.06f), new Color(0.36f, 0.32f, 0.25f), 6, 8));
        var pv = new VBoxContainer(); pv.AddThemeConstantOverride("separation", 5);
        pv.AddChild(Cap("WHAT WILL HAPPEN"));
        _previewLbl = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) };
        pv.AddChild(_previewLbl); _previewBox.AddChild(pv);
        _stepForm.AddChild(_previewBox);
        _addStepBtn = gs.Button(new Button { Text = "Add step", CustomMinimumSize = new Vector2(0, 40) });
        var boldAdd = GameFont("Bold"); if (boldAdd != null) _addStepBtn.AddThemeFontOverride("font", boldAdd);
        _addStepBtn.Modulate = new Color(0.7f, 1f, 0.7f); _addStepBtn.Pressed += AddEntry;
        _stepForm.AddChild(_addStepBtn);
        _addBox.AddChild(_stepForm);

        paneBox.AddChild(_addBox);

        // ---- edit mode: one step selected
        _editBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false }; _editBox.AddThemeConstantOverride("separation", 10);
        var editHead = new HBoxContainer(); editHead.AddThemeConstantOverride("separation", 6);
        _editTitle = Section("Edit step"); _editTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var newStep = gs.Button(new Button { Text = "New step" }); newStep.Pressed += () => { _addGroup = null; _selected.Clear(); Rebuild(); };
        editHead.AddChild(_editTitle); editHead.AddChild(newStep);
        _editBox.AddChild(editHead);
        _editName = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) };
        var boldEdit = GameFont("Bold"); if (boldEdit != null) _editName.AddThemeFontOverride("font", boldEdit); _editName.AddThemeFontSizeOverride("font_size", 16);
        _editBox.AddChild(_editName);
        _editGoal = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; _editBox.AddChild(_editGoal);
        _editValueRow = new VBoxContainer(); _editValueRow.AddThemeConstantOverride("separation", 4);
        _editRuleCap = Cap("How much?");
        _editValue = Spin(0, 1);
        _editValue.ValueChanged += v => { if (_editShown != null && !_editSync) { _editShown.Value = (int)v; _model.Touch(); } };
        _editUnit = new Label { VerticalAlignment = VerticalAlignment.Center };
        var evRow = new HBoxContainer(); evRow.AddThemeConstantOverride("separation", 8); evRow.AddChild(_editValue); evRow.AddChild(_editUnit);
        _editHint = Hint();
        _editValueRow.AddChild(_editRuleCap); _editValueRow.AddChild(evRow); _editValueRow.AddChild(_editHint); _editBox.AddChild(_editValueRow);
        _editWhenRow = new VBoxContainer(); _editWhenRow.AddThemeConstantOverride("separation", 4);
        _editWhenCap = Cap("Only when…");
        _editWhenVal = Spin(1, 1);
        _editWhenVal.ValueChanged += v => { if (_editShown != null && !_editSync) { _editShown.WhenValue = (int)v; _model.Touch(); } };
        _editWhenUnit = new Label { VerticalAlignment = VerticalAlignment.Center };
        var ewRow = new HBoxContainer(); ewRow.AddThemeConstantOverride("separation", 8); ewRow.AddChild(_editWhenVal); ewRow.AddChild(_editWhenUnit);
        _editWhenHint = Hint();
        _editWhenRow.AddChild(_editWhenCap); _editWhenRow.AddChild(ewRow); _editWhenRow.AddChild(_editWhenHint); _editBox.AddChild(_editWhenRow);
        _editInfo = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; _editInfo.AddThemeColorOverride("font_color", Muted); _editBox.AddChild(_editInfo);
        var editBtns = new HBoxContainer(); editBtns.AddThemeConstantOverride("separation", 6);
        _editRun = gs.Button(new Button { Text = "Run this now", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 36) });
        _editRun.Modulate = new Color(0.7f, 1f, 0.7f);
        _editRun.Pressed += () => { if (_editShown != null) _runner.RunFrom(_editShown); };
        var editDel = gs.Button(new Button { Text = "Remove", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 36) });
        editDel.Pressed += () => { if (_editShown != null) { var snap = _model.SnapshotFile(); if (_runner.Current == _editShown) _runner.Pause(); var e = _editShown; _selected.Remove(e); _model.Remove(e); ShowToast($"Removed '{e.TargetName}'.", snap); } };
        editBtns.AddChild(_editRun); editBtns.AddChild(editDel); _editBox.AddChild(editBtns);
        paneBox.AddChild(_editBox);
        queuePage.AddThemeConstantOverride("separation", 6);

        // Rules tab: the rules you have on the left, the forms to add them on the right (like the Queue tab)
        var rSplit = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; rSplit.AddThemeConstantOverride("separation", 12);
        var rLeftScroll = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var rLeft = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; rLeft.AddThemeConstantOverride("separation", 8); rLeftScroll.AddChild(rLeft);
        rLeft.AddChild(Section("Safety rules"));
        rLeft.AddChild(Hint("When one of these happens, the queue pauses (or skips the running step) and stops what your character is doing, so nothing goes wrong while you're away."));
        _guardRows = new VBoxContainer(); _guardRows.AddThemeConstantOverride("separation", 4); rLeft.AddChild(_guardRows);
        rLeft.AddChild(Section("When the queue finishes"));
        rLeft.AddChild(Hint("After the last step is done, your character does this instead of standing still. It doesn't apply when the queue is empty."));
        _idleLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var idleClear = gs.Button(new Button { Text = "Do nothing instead" }); idleClear.Pressed += () => { _model.Idle = null; _model.Touch(); };
        var idleRow = new HBoxContainer(); idleRow.AddThemeConstantOverride("separation", 8); idleRow.AddChild(_idleLabel); idleRow.AddChild(idleClear);
        rLeft.AddChild(Card(idleRow));
        rSplit.AddChild(rLeftScroll);

        var rPane = new PanelContainer { CustomMinimumSize = new Vector2(PaneW, 0), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var rPaneStyle = StripStyle(); rPaneStyle.ContentMarginLeft = 14; rPaneStyle.ContentMarginRight = 10; rPaneStyle.ContentMarginTop = 12; rPaneStyle.ContentMarginBottom = 12;
        rPane.AddThemeStyleboxOverride("panel", rPaneStyle);
        var rPaneScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var rPaneBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; rPaneBox.AddThemeConstantOverride("separation", 10);
        rPaneScroll.AddChild(rPaneBox); rPane.AddChild(rPaneScroll); rSplit.AddChild(rPane);

        rPaneBox.AddChild(Section("Add a safety rule"));
        _guardForm = new VBoxContainer(); _guardForm.AddThemeConstantOverride("separation", 8);
        _guardForm.AddChild(Cap("What should happen?"));
        _guardAct = Drop(new OptionButton()); _guardAct.AddItem("Pause the whole queue"); _guardAct.AddItem("Skip the running step, then carry on");
        _guardForm.AddChild(_guardAct);
        _guardForm.AddChild(Cap("…when"));
        _guardKind = Drop(new OptionButton()); _guardKind.AddItem("my HP drops below (fights only)"); _guardKind.AddItem("my combat food drops below (fights only)"); _guardKind.AddItem("I own fewer than (an item)");
        _guardKind.AddItem("my bank has fewer than (free slots)"); _guardKind.AddItem("my ammo or spell casts drop below (fights only)"); _guardKind.AddItem("my prayer points drop below (fights only)"); _guardKind.AddItem("my gold drops below");
        _guardKind.ItemSelected += _ => RefreshGuardForm();
        _guardValue = Spin(1, 30); _guardValue.ValueChanged += _ => RefreshGuardForm();
        _guardUnit = new Label { VerticalAlignment = VerticalAlignment.Center };
        var f5 = new HBoxContainer(); f5.AddThemeConstantOverride("separation", 8); f5.AddChild(_guardValue); f5.AddChild(_guardUnit);
        _guardItemBox = new VBoxContainer(); _guardItemBox.AddThemeConstantOverride("separation", 4);
        _guardItemBox.AddChild(Cap("Which item? (search any item)"));
        _gItemSearch = new LineEdit { PlaceholderText = "type at least 2 letters…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        _gItemPick = Drop(new OptionButton()); _gItemPick.ItemSelected += _ => RefreshGuardForm();
        _gItemSearch.TextChanged += t =>
        {
            _gItemPick.Clear(); _gItemMatches.Clear();
            if (_ctx.CurrentGame is Game gg && t.Trim().Length >= 2) { _gItemMatches = Skills.AllItems(gg).Where(i => i.Name.Contains(t.Trim(), StringComparison.OrdinalIgnoreCase)).Take(40).ToList(); foreach (var m in _gItemMatches) _gItemPick.AddItem(m.Name); }
            RefreshGuardForm();
        };
        _guardItemBox.AddChild(_gItemSearch); _guardItemBox.AddChild(_gItemPick);
        _guardForm.AddChild(_guardKind); _guardForm.AddChild(_guardItemBox); _guardForm.AddChild(f5);
        var addG = gs.Button(new Button { Text = "Add safety rule", CustomMinimumSize = new Vector2(0, 36) }); addG.Pressed += AddGuard; _guardForm.AddChild(addG);
        RefreshGuardForm();
        rPaneBox.AddChild(_guardForm);

        rPaneBox.AddChild(new HSeparator());
        rPaneBox.AddChild(Section("When the queue finishes"));
        rPaneBox.AddChild(Cap("What should your character do?"));
        _idleSkill = Drop(new OptionButton()); foreach (var n in Skills.Names.Where(n => n is not ("Sell" or "Equip"))) _idleSkill.AddItem(n);
        _idleSkill.ItemSelected += _ => FillIdleTargets();
        _idleTarget = Drop(new OptionButton());
        var idleSet = gs.Button(new Button { Text = "Do this when the queue finishes", CustomMinimumSize = new Vector2(0, 36) }); idleSet.Pressed += SetIdle;
        rPaneBox.AddChild(_idleSkill); rPaneBox.AddChild(_idleTarget); rPaneBox.AddChild(idleSet);
        rulesPage.AddChild(rSplit);

        // Saved tab: the saved queues on the left, saving and sharing on the right (like the other tabs)
        var sSplit = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; sSplit.AddThemeConstantOverride("separation", 12);
        var sLeftScroll = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var sLeft = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; sLeft.AddThemeConstantOverride("separation", 8); sLeftScroll.AddChild(sLeft);
        sLeft.AddChild(Section("Saved queues"));
        sLeft.AddChild(Hint("Loading one replaces the queue you have now. Undo brings it back."));
        _savedRows = new VBoxContainer(); _savedRows.AddThemeConstantOverride("separation", 4); sLeft.AddChild(_savedRows);
        sSplit.AddChild(sLeftScroll);

        var sPane = new PanelContainer { CustomMinimumSize = new Vector2(PaneW, 0), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var sPaneStyle = StripStyle(); sPaneStyle.ContentMarginLeft = 14; sPaneStyle.ContentMarginRight = 10; sPaneStyle.ContentMarginTop = 12; sPaneStyle.ContentMarginBottom = 12;
        sPane.AddThemeStyleboxOverride("panel", sPaneStyle);
        var sPaneScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var sPaneBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; sPaneBox.AddThemeConstantOverride("separation", 10);
        sPaneScroll.AddChild(sPaneBox); sPane.AddChild(sPaneScroll); sSplit.AddChild(sPane);

        sPaneBox.AddChild(Section("Save the current queue"));
        sPaneBox.AddChild(Cap("Name"));
        _saveName = new LineEdit { PlaceholderText = "for example: Ore stock", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var saveB = gs.Button(new Button { Text = "Save current queue", CustomMinimumSize = new Vector2(0, 36) }); saveB.Pressed += SaveCurrent;
        sPaneBox.AddChild(_saveName); sPaneBox.AddChild(saveB);
        sPaneBox.AddChild(new HSeparator());
        sPaneBox.AddChild(Section("Share a queue"));
        sPaneBox.AddChild(Hint("A share code is a line of text that holds your whole queue. Copy yours to send it to someone, or paste one you got to add it to your saved queues."));
        var copyB = gs.Button(new Button { Text = "Copy a code for my current queue", CustomMinimumSize = new Vector2(0, 36) }); copyB.Pressed += CopyCode;
        _codeBox = new LineEdit { PlaceholderText = "paste a code here (starts with TQ1:)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        var impB = gs.Button(new Button { Text = "Import this code", CustomMinimumSize = new Vector2(0, 36) }); impB.Pressed += ImportCode;
        sPaneBox.AddChild(copyB); sPaneBox.AddChild(_codeBox); sPaneBox.AddChild(impB);
        sPaneBox.AddChild(Hint("An imported queue is saved under the name above, or under today's date if the name is empty."));
        savedPage.AddChild(sSplit);
        FillSaved();

        // footer: safety rules as chips, shortcuts to the other tabs
        _footer = new HBoxContainer(); _footer.AddThemeConstantOverride("separation", 6);
        box.AddChild(_footer);
        // toast: what just happened, with Undo when it can be undone
        _msg = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(300, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        _msg.AddThemeColorOverride("font_color", new Color(0.16f, 0.14f, 0.09f));
        var boldMsg = GameFont("Bold"); if (boldMsg != null) _msg.AddThemeFontOverride("font", boldMsg);
        _undoBtn = gs.Button(new Button { Text = "Undo", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        _undoBtn.Pressed += UndoLast;
        var toastRow = new HBoxContainer(); toastRow.AddThemeConstantOverride("separation", 14); toastRow.AddChild(_msg); toastRow.AddChild(_undoBtn);
        _toast = new PanelContainer { Visible = false };
        var tsb = Round(new Color(0.94f, 0.90f, 0.81f), null, 8, 0); tsb.ContentMarginLeft = 16; tsb.ContentMarginRight = 10; tsb.ContentMarginTop = 8; tsb.ContentMarginBottom = 8;
        _toast.AddThemeStyleboxOverride("panel", tsb); _toast.AddChild(toastRow);
        box.AddChild(_toast);
        var sizeRow = new HBoxContainer(); sizeRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); sizeRow.AddChild(ResizeHandle(holder));
        box.AddChild(sizeRow);
        ApplySize(holder, _size);
        _formReady = true; RefreshForm();
        ShowTab(0);
        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
    }

    /// <summary>Used by the dev driver: type into the item search box.</summary>
    public void Search(string text) { Ensure(); _itemSearch.Text = text; FillItems(text); }

    private void FillItems(string text)
    {
        _itemPick.Clear(); _itemMatches.Clear();
        if (_ctx.CurrentGame is not Game g || text.Trim().Length < 2) return;
        var q = text.Trim();
        _itemMatches = Skills.AllItems(g).Where(i => i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(40).ToList();
        foreach (var m in _itemMatches) _itemPick.AddItem(m.Name);
    }

    private void PrepareRestart()
    {
        // restarting after a pause/finish: anything not Done runs again
        foreach (var e in _model.Entries.Where(e => e.State is EntryState.Failed or EntryState.Skipped)) { e.State = EntryState.Pending; e.Note = ""; }
        _model.Touch();
    }

    private bool CurrentGoal(out Goal goal, out string why)
    {
        goal = new(); why = "";
        if (_shownRules.Count == 0) { why = "Pick a target first."; return false; }
        var rule = _shownRules[Math.Max(0, Math.Min(_rule.Selected, _shownRules.Count - 1))].Rule;
        (string Id, string Name)? item = _itemPick.Selected >= 0 && _itemPick.Selected < _itemMatches.Count ? _itemMatches[_itemPick.Selected] : null;
        if (rule == RuleType.ItemAtLeast && item == null) { why = "Search and pick an item first (the Item row)."; return false; }
        goal = new Goal { Rule = rule, Value = (int)_value.Value, ItemId = rule == RuleType.ItemAtLeast ? item!.Value.Id : "", ItemName = rule == RuleType.ItemAtLeast ? item!.Value.Name : "" };
        return true;
    }

    private void ShowPending()
    {
        var t = _target.Selected >= 0 && _target.Selected < _shownTargets.Count ? _shownTargets[_target.Selected] : null;
        _pendingLbl.Visible = _pendingGoals.Count > 0;
        _pendingLbl.Text = "Goals so far: " + string.Join("  or  ", _pendingGoals.Select(g => g.Describe(t?.Skill, t?.Product?.DisplayName.ToString()))) + "  — pick one more and press Add";
    }

    private void AddOrGoal()
    {
        if (_pendingGoals.Count >= 3) { _msg.Text = "At most 4 goals per step."; return; }
        if (!CurrentGoal(out var g, out var why)) { _msg.Text = why; return; }
        _msg.Text = ""; _pendingGoals.Add(g); ShowPending();
    }

    private void FillLoadouts()
    {
        var fresh = _ctx.CurrentGame is Game g ? Skills.Loadouts(g) : new();
        if (fresh.Count == _loadouts.Count && _loadoutPick.ItemCount == fresh.Count + 1) return;
        _loadouts = fresh;
        _loadoutPick.Clear(); _loadoutPick.AddItem("keep what I wear");
        foreach (var l in _loadouts) _loadoutPick.AddItem(l.Name);
    }

    private SkillTarget? PickedTarget() => _target.Selected >= 0 && _target.Selected < _shownTargets.Count ? _shownTargets[_target.Selected] : null;
    private RuleType PickedRule() => _shownRules.Count == 0 ? RuleType.Gain : _shownRules[Math.Max(0, Math.Min(_rule.Selected, _shownRules.Count - 1))].Rule;
    private (string Id, string Name)? PickedItem() => _itemPick.Selected >= 0 && _itemPick.Selected < _itemMatches.Count ? _itemMatches[_itemPick.Selected] : null;

    /// <summary>Show only the controls that matter for what is being added, and refresh the preview.</summary>
    private void RefreshForm()
    {
        if (!_formReady) return;
        var t = PickedTarget(); var rule = PickedRule(); var when = Whens[Math.Max(0, _when.Selected)].When;
        _whatBox.Visible = true; _stepForm.Visible = true;
        _itemBox.Visible = t?.NeedsItem == true || rule == RuleType.ItemAtLeast || when is WhenType.ItemBelow or WhenType.ItemAtLeast;
        _loadoutBox.Visible = t?.IsCombat == true;
        _value.Visible = rule != RuleType.Forever;
        _whenValue.Visible = when != WhenType.Always;
        _ingrBox.Visible = IngredientsApply(t, rule);
        _previewBox.Visible = true;
        RefreshHints(t, rule, when); RefreshPreview();
    }

    /// <summary>Plain words next to the number fields, and one line saying what the chosen option does.</summary>
    private void RefreshHints(SkillTarget? t, RuleType rule, WhenType when)
    {
        var h = HintText(rule, when, t?.Product?.DisplayName.ToString() ?? "items", PickedItem()?.Name ?? "the item you pick above", t?.Skill ?? "the skill", (int)_value.Value, (int)_whenValue.Value);
        (_valueUnit.Text, _ruleHint.Text, _whenUnit.Text, _whenHint.Text) = h;
        _ruleHint.Visible = _ruleHint.Text != ""; _whenHint.Visible = _whenHint.Text != "";
        _valueUnit.Visible = _valueUnit.Text != ""; _whenUnit.Visible = _whenUnit.Text != "";
    }

    private static (string RuleUnit, string RuleHint, string WhenUnit, string WhenHint) HintText(RuleType rule, WhenType when, string prod, string item, string skill, int nv, int wv)
    {
        string n = nv.ToString("N0"), w = wv.ToString("N0");
        var (ru, rh) = rule switch
        {
            RuleType.Gain => (prod, $"Stops after it has gained {n} {prod} (on top of what you have now)."),
            RuleType.OwnAtLeast => (prod, $"Stops once you own {n} {prod} in total, counting what you already have."),
            RuleType.ItemAtLeast => (item, $"Stops once you own {n} {item} in total."),
            RuleType.Kills => ("enemies", $"Stops after {n} kills."),
            RuleType.LevelReach => ("", $"Stops when {skill} reaches level {n}."),
            RuleType.KnowledgeGain => ("knowledge", $"Stops after gaining {n} more knowledge."),
            RuleType.Knowledge => ("knowledge", $"Stops when the constellation has {n} knowledge in total."),
            RuleType.Nodes => ("nodes", $"Stops when {n} minor nodes are available."),
            RuleType.Minutes => ("minutes", $"Stops after {n} minutes."),
            RuleType.Forever => ("", "Never stops by itself, so the steps after it won't run until you move on."),
            _ => ("", "Does it once, then moves on."),
        };
        var (wu, wh) = when switch
        {
            WhenType.ProductBelow => (prod, $"Skipped when you already own {w} {prod} or more."),
            WhenType.ProductAtLeast => (prod, $"Skipped when you own fewer than {w} {prod}."),
            WhenType.ItemBelow => (item, $"Skipped when you already own {w} {item} or more."),
            WhenType.ItemAtLeast => (item, $"Skipped when you own fewer than {w} {item}."),
            WhenType.LevelBelow => ("", $"Skipped when {skill} level is {w} or higher."),
            WhenType.LevelAtLeast => ("", $"Skipped when {skill} level is below {w}."),
            _ => ("", ""),
        };
        return (ru, rh, wu, wh);
    }

    /// <summary>The safety-rule form (Rules tab): the item picker only for item rules, and the unit next to the number.</summary>
    private void RefreshGuardForm()
    {
        if (_guardKind == null) return;
        _guardItemBox.Visible = _guardKind.Selected == 2;
        _guardUnit.Text = _guardKind.Selected switch { 0 => "% of my max HP", 1 => "food left", 3 => "free slots", 4 => "shots or casts", 5 => "prayer points", 6 => "gold", _ => _gItemPick.Selected >= 0 && _gItemPick.Selected < _gItemMatches.Count ? _gItemMatches[_gItemPick.Selected].Name : "(pick the item above)" };
    }

    private static bool IngredientsApply(SkillTarget? t, RuleType rule) => t?.Product != null && t.Ingredients != null && rule is RuleType.Gain or RuleType.OwnAtLeast;

    /// <summary>The one step the form describes (null + why when something is missing).</summary>
    private QueueEntry? BuildEntry(out string why)
    {
        why = "";
        var t = PickedTarget();
        if (t == null || _shownRules.Count == 0) { why = "Pick a skill and a target first."; return null; }
        var rule = PickedRule();
        var when = Whens[Math.Max(0, _when.Selected)].When;
        var item = PickedItem();
        if ((rule == RuleType.ItemAtLeast || when is WhenType.ItemBelow or WhenType.ItemAtLeast || t.NeedsItem) && item == null) { why = "Search and pick an item first (the Item box)."; return null; }
        var entry = new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.NeedsItem ? $"{(t.Skill == "Sell" ? "Sell" : t.Id == "equip" ? "Equip" : t.Id == "unequip" ? "Take off" : t.Id == "bait" ? "Bait" : "Food " + t.Id[5..])} {item!.Value.Name}" : t.Name, Rule = rule, Value = rule == RuleType.Once ? (int)_value.Value : Math.Max(1, (int)_value.Value), When = when, WhenValue = (int)_whenValue.Value, ItemId = item?.Id ?? "", ItemName = item?.Name ?? "" };
        if (_pendingGoals.Count > 0)
        {   // the goals gathered with "+ or" come first; the form's own goal is the last one
            var all = _pendingGoals.Concat(new[] { new Goal { Rule = rule, Value = (int)_value.Value, ItemId = rule == RuleType.ItemAtLeast ? item?.Id ?? "" : "", ItemName = rule == RuleType.ItemAtLeast ? item?.Name ?? "" : "" } }).ToList();
            entry.Rule = all[0].Rule; entry.Value = all[0].Value; entry.ItemId = all[0].ItemId != "" ? all[0].ItemId : entry.ItemId; entry.ItemName = all[0].ItemName != "" ? all[0].ItemName : entry.ItemName;
            entry.Extra = all.Skip(1).ToList();
        }
        if (t.IsCombat && _loadoutPick.Selected > 0 && _loadoutPick.Selected <= _loadouts.Count) { entry.Loadout = _loadouts[_loadoutPick.Selected - 1].Id; entry.LoadoutName = _loadouts[_loadoutPick.Selected - 1].Name; }
        return entry;
    }

    /// <summary>The steps the Add button would put in the queue: the ingredients' steps first (when asked for), then the step itself.</summary>
    private List<QueueEntry> BuildSteps(out string note)
    {
        note = "";
        var entry = BuildEntry(out var why);
        if (entry == null) { note = why; return new(); }
        var t = PickedTarget()!;
        var steps = new List<QueueEntry>();
        if (_ingr.ButtonPressed && IngredientsApply(t, entry.Rule) && _pendingGoals.Count == 0 && _ctx.CurrentGame is Game g)
        {
            int net = entry.Rule == RuleType.Gain ? entry.Value : Math.Max(0, entry.Value - Math.Max(0, Skills.CountItem(g, t.Product!.Id)));
            if (net <= 0) { note = $"You already own {entry.Value:N0} {t.Product!.DisplayName}: nothing to add."; return steps; }
            var r = Planner.Plan(g, _targets, t.Product!.Id, net);
            var chain = r.Steps.ToList();
            if (chain.Count > 0)
            {   // the planner's last step is the product's own step, which the form already describes
                var last = chain[^1]; var lt = _targets.FirstOrDefault(x => x.Skill == last.Skill && x.Id == last.TargetId);
                if (lt?.Product == t.Product) chain.RemoveAt(chain.Count - 1);
            }
            foreach (var c in chain.Where(c => c.Rule == RuleType.Gain))
            {   // a condition on the product holds the whole chain back (an ingredient step has no item of its own to test)
                switch (entry.When)
                {
                    case WhenType.ProductBelow: c.When = WhenType.ItemBelow; c.WhenValue = entry.WhenValue; c.ItemId = t.Product!.Id; c.ItemName = t.Product.DisplayName.ToString(); break;
                    case WhenType.ProductAtLeast: c.When = WhenType.ItemAtLeast; c.WhenValue = entry.WhenValue; c.ItemId = t.Product!.Id; c.ItemName = t.Product.DisplayName.ToString(); break;
                    case WhenType.ItemBelow or WhenType.ItemAtLeast: c.When = entry.When; c.WhenValue = entry.WhenValue; c.ItemId = entry.ItemId; c.ItemName = entry.ItemName; break;
                    case WhenType.LevelBelow or WhenType.LevelAtLeast: c.When = entry.When; c.WhenValue = entry.WhenValue; break;
                }
            }
            steps.AddRange(chain);
            if (r.Missing.Count > 0) note = "Cannot make: " + string.Join("; ", r.Missing);
        }
        steps.Add(entry);
        return steps;
    }

    private void RefreshPreview()
    {
        var steps = BuildSteps(out var note);
        _addStepBtn.Text = steps.Count > 1 ? $"Add {steps.Count} steps to the queue" : "Add step";
        if (steps.Count == 0) { _previewLbl.Text = note == "" ? "Nothing to add yet." : note; return; }
        double total = 0; bool unknown = false;
        var lines = new List<string>();
        for (int i = 0; i < steps.Count; i++)
        {
            var e = steps[i]; var tg = _targets.FirstOrDefault(x => x.Skill == e.Skill && x.Id == e.TargetId);
            var est = _runner.Estimate(e, tg);
            if (est is double ms) total += ms; else if (e.Rule is not (RuleType.Once or RuleType.Forever)) unknown = true;
            var wh = e.DescribeWhen(tg?.Product?.DisplayName.ToString());
            lines.Add($"{(steps.Count > 1 ? i + 1 + ". " : "")}{e.Skill}: {e.TargetName} — {e.Describe(tg?.Product?.DisplayName.ToString())}{(est is double m2 && m2 > 0 ? "  (about " + Pace.Format(m2) + ")" : "")}{(wh != "" ? "\n    " + wh : "")}");
        }
        var text = string.Join("\n", lines);
        if (steps.Count > 1 && total > 0) text += $"\nTotal: about {Pace.Format(total)}{(unknown ? " + more" : "")}";
        if (note != "") text += "\n" + note;
        _previewLbl.Text = text;
    }

    /// <summary>Set by the "+" on a group header: the next step added from the form goes into that group.</summary>
    private string? _addGroup;
    public void DevMode(int m) { _selected.Clear(); ShowTab(m == 2 ? 1 : 0); Rebuild(); }
    public string DevGuardForm(string spec)
    {   Ensure(); // kind|value[|item search]
        var a = spec.Split('|'); _guardKind.Select(int.Parse(a[0])); _guardValue.Value = double.Parse(a[1]);
        if (a.Length > 2) { _gItemSearch.Text = a[2]; _gItemSearch.EmitSignal(LineEdit.SignalName.TextChanged, a[2]); if (_gItemPick.ItemCount > 0) _gItemPick.Select(0); }
        RefreshGuardForm(); AddGuard(); return _msg.Text == "" ? "added" : _msg.Text;
    }
    public string DevIdleForm(string spec)
    {   Ensure(); if (_targets.Count == 0 && _ctx.CurrentGame is Game g0) _targets = Skills.All(g0);
        var a = spec.Split('|');
        for (int i = 0; i < _idleSkill.ItemCount; i++) if (_idleSkill.GetItemText(i) == a[0]) _idleSkill.Select(i);
        FillIdleTargets();
        int ti = _idleShown.FindIndex(t => t.Name == a[1]); if (ti < 0) return "no target; have " + string.Join(", ", _idleShown.Select(t => t.Name));
        _idleTarget.Select(ti); SetIdle(); return _msg.Text == "" ? _idleLabel.Text : _msg.Text;
    }
    public string DevPlus(string group) { _addGroup = _model.Entries.FirstOrDefault(e => e.GroupName == group)?.GroupId; return _addGroup == null ? "no such group" : "next step goes into " + group; }

    private void AddEntry()
    {
        var steps = BuildSteps(out var note);
        if (steps.Count == 0) { _msg.Text = note == "" ? "Nothing to add." : note; return; }
        var t = PickedTarget()!;
        var into = _addGroup == null ? null : _model.Entries.Where(x => x.GroupId == _addGroup).ToList();
        if (into is { Count: > 0 })
        {   // "+" on a group header: the new steps join that group
            foreach (var st in steps) { st.GroupId = into[0].GroupId; st.GroupName = into[0].GroupName; st.GroupKeep = into[0].GroupKeep; st.GroupOff = into[0].GroupOff; }
        }
        else if (steps.Count > 1)
        {   // the steps of one plan stay together as a group
            var last = steps[^1]; var gid = Guid.NewGuid().ToString("N")[..8];
            var gname = $"{t.Product?.DisplayName.ToString() ?? last.TargetName}  ·  " + (last.Rule == RuleType.OwnAtLeast ? $"own {last.Value:N0}" : $"make {last.Value:N0}");
            foreach (var st in steps) { st.GroupId = gid; st.GroupName = gname; }
        }
        var snapAdd = _model.SnapshotFile();
        _model.InsertAfter(into is { Count: > 0 } ? into[^1] : null, steps); _pendingGoals.Clear(); ShowPending(); _addGroup = null;
        ShowToast($"Added {steps.Count} step{(steps.Count == 1 ? "" : "s")}." + (note != "" ? "  " + note : ""), snapAdd);
        if (t.IsCombat && !_model.Guards.Any(x => x.Enabled && x.Kind == GuardKind.HpBelow))
        {   // fights get a safety net by default; remove it on the Rules tab if you don't want it
            _model.AddGuard(new Guard { Kind = GuardKind.HpBelow, Value = 40 });
            ShowToast("Added the steps and a safety rule: the queue stops if HP drops below 40%.", snapAdd);
        }
        RefreshForm();
    }

    /// <summary>Right pane: the add form, or (one step selected) the editor for that step.</summary>
    private void UpdatePane()
    {
        if (!_formReady) return;
        var one = _selected.Count == 1 ? _selected.First() : null;
        _addBox.Visible = one == null; _editBox.Visible = one != null;
        if (one == null) { _editShown = null; return; }
        var tgt = _targets.FirstOrDefault(t => t.Skill == one.Skill && t.Id == one.TargetId);
        var product = tgt?.Product?.DisplayName.ToString();
        if (!ReferenceEquals(one, _editShown))
        {
            _editShown = one; _editSync = true; _editValue.SetValueNoSignal(one.Value); _editWhenVal.SetValueNoSignal(one.WhenValue); _editSync = false;
        }
        _editValueRow.Visible = one.Rule != RuleType.Forever;
        _editName.Text = $"{one.Skill}: {one.TargetName}";
        _editGoal.Visible = false;   // the fields below say it all
        var h = HintText(one.Rule, one.When, product ?? "items", one.ItemName != "" ? one.ItemName : "the picked item", one.Skill, (int)_editValue.Value, (int)_editWhenVal.Value);
        _editRuleCap.Text = Rules.FirstOrDefault(r => r.Rule == one.Rule).Label ?? "How much?";
        (_editUnit.Text, _editHint.Text, _editWhenUnit.Text, _editWhenHint.Text) = h;
        _editUnit.Visible = _editUnit.Text != ""; _editHint.Visible = _editHint.Text != "";
        _editWhenRow.Visible = one.When != WhenType.Always;
        _editWhenCap.Text = Whens.First(x => x.When == one.When).Label; _editWhenUnit.Visible = _editWhenUnit.Text != ""; _editWhenHint.Visible = _editWhenHint.Text != "";
        var est = _runner.Estimate(one, tgt);
        var state = one.State switch { EntryState.Running => "Running", EntryState.Done => "Done", EntryState.Failed => "Failed", EntryState.Skipped => "Skipped", _ => "Waiting" };
        _editInfo.Text = state + (one.State == EntryState.Running && _runner.Progress != "" ? "  ·  " + _runner.Progress : one.State == EntryState.Done && one.Note != "" ? "  ·  " + one.Note : "") + (est is double ms && ms > 0 && one.State is EntryState.Pending or EntryState.Running ? $"\nTime left: about {Pace.Format(ms)}" : "") + (one.State is EntryState.Failed && one.Note != "" ? "\n" + one.Note : "");
        _editRun.Text = one.State is EntryState.Failed or EntryState.Skipped ? "Retry from here" : "Run this now";
    }

    private List<Control> _pages = new();
    private List<Button> _tabs = new();

    public void ShowTab(int i)
    {
        for (int k = 0; k < _pages.Count; k++) { _pages[k].Visible = k == i; _tabs[k].SetPressedNoSignal(k == i); _tabs[k].Modulate = k == i ? Colors.White : new Color(0.75f, 0.75f, 0.75f); }
    }

    private static readonly Color Muted = new(0.70f, 0.67f, 0.60f);
    private static readonly Color Gold = new(0.85f, 0.64f, 0.25f);
    private static readonly Color Green = new(0.56f, 0.82f, 0.54f);
    private static readonly Color Salmon = new(0.93f, 0.60f, 0.50f);

    private static StyleBoxFlat Round(Color bg, Color? border = null, int r = 4, int m = 0)
    {
        var sb = new StyleBoxFlat { BgColor = bg, CornerRadiusTopLeft = r, CornerRadiusTopRight = r, CornerRadiusBottomLeft = r, CornerRadiusBottomRight = r, ContentMarginLeft = m, ContentMarginRight = m, ContentMarginTop = m, ContentMarginBottom = m };
        if (border is Color c) { sb.BorderColor = c; sb.SetBorderWidthAll(1); }
        return sb;
    }

    private static StyleBoxFlat StripStyle() { var sb = Round(new Color(0.05f, 0.05f, 0.05f, 0.85f), new Color(0.30f, 0.27f, 0.20f), 6); sb.ContentMarginLeft = 12; sb.ContentMarginRight = 12; sb.ContentMarginTop = 10; sb.ContentMarginBottom = 10; return sb; }

    /// <summary>A thin progress bar in the game's gold.</summary>
    private static ProgressBar Bar(float height)
    {
        var b = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(0, height), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        b.AddThemeStyleboxOverride("background", Round(new Color(0.23f, 0.20f, 0.16f), null, (int)(height / 2)));
        b.AddThemeStyleboxOverride("fill", Round(Gold, null, (int)(height / 2)));
        return b;
    }

    private static void BarColor(ProgressBar b, Color c) => b.AddThemeStyleboxOverride("fill", Round(c, null, (int)(b.CustomMinimumSize.Y / 2)));

    private void UpdateHeader()
    {
        bool running = _runner.State == RunnerState.Running;
        _startPause.Text = running ? "Pause" : "Start";
        _startPause.Modulate = running ? new Color(1f, 0.85f, 0.5f) : new Color(0.7f, 1f, 0.7f);
        var cur = _runner.Current;
        var t = cur == null ? null : _targets.FirstOrDefault(x => x.Skill == cur.Skill && x.Id == cur.TargetId);
        if (running && cur != null)
        {
            var product = t?.Product?.DisplayName.ToString();
            _nowName.Text = $"{cur.Skill}: {cur.TargetName}";
            var est = _runner.Estimate(cur, t);
            _nowDetail.Text = _runner.Progress + (est is double ms && ms > 0 ? $"  ·  {Pace.Format(ms)} left" : "");
            _nowBar.Value = _runner.Fraction; BarColor(_nowBar, Gold);
        }
        else
        {
            _nowName.Text = running ? (_runner.Idling ? "Watching your stock" : "Starting…") : _runner.State == RunnerState.Paused ? "Paused" : "Nothing running";
            _nowDetail.Text = ""; _nowBar.Value = 0;
        }
        _totalLine.Text = running ? TotalLeftLine() : _runner.Status is { Length: > 0 } and not "Idle" ? _runner.Status : $"{_model.Entries.Count} step{(_model.Entries.Count == 1 ? "" : "s")} in the queue. Press Start to run them.";
    }

    private string TotalLeftLine()
    {
        int open = _model.Entries.Count(e => e.IsOrdered() && e.State is EntryState.Pending or EntryState.Running);
        var left = TotalLeft().Trim().TrimStart('(').TrimEnd(')');
        return open == 0 ? _runner.Status : $"{(left == "" ? "" : "Whole queue done in " + left.Replace(" left", "") + "  ·  ")}{open} step{(open == 1 ? "" : "s")} left";
    }

    // ---- toast with undo
    private void ShowToast(string text, string? snapshot)
    {
        _msg.Text = text; _undoSnap = snapshot; _undoText = text; UpdateToast();
    }

    private void UndoLast()
    {
        if (_undoSnap == null) return;
        var snap = _undoSnap; _undoSnap = null;
        if (_runner.State == RunnerState.Running) _runner.Pause();
        _model.RestoreFile(snap); _selected.Clear(); _anchor = null;
        _msg.Text = "Undone."; _lastToast = ""; UpdateToast();
    }

    /// <summary>Show the toast while there is a message; drop it (and its Undo) a few seconds after the last change.</summary>
    private void UpdateToast()
    {
        var text = _msg.Text;
        if (text != _lastToast) { _lastToast = text; _toastAt = Godot.Time.GetTicksMsec(); }
        if (text != "" && Godot.Time.GetTicksMsec() - _toastAt > 9000) { _msg.Text = ""; _undoSnap = null; text = ""; _lastToast = ""; }
        _toast.Visible = text != "";
        _undoBtn.Visible = _undoSnap != null && text == _undoText;
    }

    /// <summary>The footer: one chip per safety rule (click to switch it on/off), and shortcuts.</summary>
    private void RefreshFooter()
    {
        if (_footer == null) return;
        foreach (var c in _footer.GetChildren()) { _footer.RemoveChild(c); c.QueueFree(); }
        var gs = _ctx.GameStyle;
        var cap = new Label { Text = "SAFETY" }; cap.AddThemeFontSizeOverride("font_size", 11); cap.AddThemeColorOverride("font_color", Muted); _footer.AddChild(cap);
        Button Chip(string text, Action act, string tip, Color? tint = null)
        {
            var b = gs.Button(new Button { Text = text, TooltipText = tip });
            b.AddThemeFontSizeOverride("font_size", 12); if (tint is Color c) b.Modulate = c;
            b.Pressed += act; _footer.AddChild(b); return b;
        }
        var guards = _model.Guards.ToList();
        if (guards.Count == 0) { var none = new Label { Text = "no safety rules" }; none.AddThemeFontSizeOverride("font_size", 12); none.AddThemeColorOverride("font_color", Muted); _footer.AddChild(none); }
        foreach (var gd in guards.Take(3))
        {
            var g2 = gd;
            Chip((g2.SkipStep ? "Skip step if " : "Pause if ") + g2.Describe(), () => { g2.Enabled = !g2.Enabled; _model.Touch(); }, g2.Enabled ? "On. Click to switch it off." : "Off. Click to switch it on.", g2.Enabled ? new Color(0.7f, 1f, 0.7f) : new Color(0.6f, 0.6f, 0.6f));
        }
        if (guards.Count > 3) Chip($"+{guards.Count - 3} more", () => ShowTab(1), "See all rules");
        Chip($"Saved queues: {Saved.Names.Count()}", () => ShowTab(2), "Open the Saved tab");
        _footer.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        Chip("+ Add rule", () => ShowTab(1), "Open the Rules tab to add a safety rule");
    }

    /// <summary>A heading inside a tab, in the cream of the game's ribbons.</summary>
    private static Label Section(string text)
    {
        var l = new Label { Text = text };
        var bold = GameFont("Bold"); if (bold != null) l.AddThemeFontOverride("font", bold);
        l.AddThemeFontSizeOverride("font_size", 16);
        l.AddThemeColorOverride("font_color", Colors.White);
        return l;
    }

    /// <summary>A dark inset row, like the game's stat rows.</summary>
    private static PanelContainer Card(Control content, bool selected = false)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var sb = new StyleBoxFlat { BgColor = selected ? new Color(0.16f, 0.14f, 0.07f, 0.95f) : new Color(0.05f, 0.05f, 0.05f, 0.85f), BorderColor = selected ? new Color(0.93f, 0.84f, 0.6f) : new Color(0.22f, 0.22f, 0.22f), CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 5, ContentMarginBottom = 5 };
        sb.SetBorderWidthAll(1);
        card.AddThemeStyleboxOverride("panel", sb); card.AddChild(content); return card;
    }

    /// <summary>"about 1h 20m left" for the whole queue; "+ more" when some steps cannot be estimated yet.</summary>
    private string TotalLeft()
    {
        if (_runner.State != RunnerState.Running) return "";
        double total = 0; bool unknown = false; int open = 0;
        foreach (var e in _model.Entries)
        {
            if (!e.IsOrdered() || e.State is not (EntryState.Pending or EntryState.Running)) continue;
            open++; var ms = _runner.Estimate(e, _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId));
            if (ms is double m) total += m; else unknown = true;
        }
        if (open == 0 || (total <= 0 && unknown)) return "";
        return $"   (about {Pace.Format(total)} left{(unknown ? " + more" : "")})";
    }

    private void FillIdleTargets()
    {
        if (_idleSkill == null) return;
        var keep = _idleShown.Count > 0 && _idleTarget.Selected >= 0 && _idleTarget.Selected < _idleShown.Count ? _idleShown[_idleTarget.Selected].Id : null;
        _idleTarget.Clear();
        string sk = _idleSkill.Selected >= 0 ? _idleSkill.GetItemText(_idleSkill.Selected) : "";
        _idleShown = _targets.Where(t => t.Unlocked && t.Skill == sk && t.Instant == null).ToList();
        foreach (var t in _idleShown) _idleTarget.AddItem(t.Name);
        int again = keep == null ? -1 : _idleShown.FindIndex(t => t.Id == keep); if (again >= 0) _idleTarget.Select(again);
    }

    private void SetIdle()
    {
        if (_idleTarget.Selected < 0 || _idleTarget.Selected >= _idleShown.Count) { _msg.Text = "Pick a skill and a target for your character to do."; return; }
        var t = _idleShown[_idleTarget.Selected];
        _msg.Text = ""; _model.Idle = new IdleAction { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name }; _model.Touch();
    }

    private static (Color Bg, Color Fg) SkillColors(string skill) => skill switch
    {
        "Mining" => (new Color(0.23f, 0.29f, 0.37f), new Color(0.81f, 0.88f, 0.97f)),
        "Smithing" => (new Color(0.37f, 0.25f, 0.15f), new Color(0.96f, 0.83f, 0.66f)),
        "Woodcutting" => (new Color(0.18f, 0.29f, 0.18f), new Color(0.79f, 0.94f, 0.77f)),
        "Fishing" => (new Color(0.15f, 0.29f, 0.31f), new Color(0.74f, 0.93f, 0.95f)),
        "Cooking" => (new Color(0.35f, 0.18f, 0.16f), new Color(0.97f, 0.79f, 0.76f)),
        "Combat" => (new Color(0.40f, 0.15f, 0.15f), new Color(0.98f, 0.75f, 0.75f)),
        "Astrology" => (new Color(0.25f, 0.20f, 0.40f), new Color(0.84f, 0.79f, 0.98f)),
        _ => (new Color(0.27f, 0.25f, 0.21f), new Color(0.90f, 0.86f, 0.78f)),
    };

    private static Control Badge(string skill)
    {
        var (bg, fg) = SkillColors(skill);
        var p = new PanelContainer { CustomMinimumSize = new Vector2(40, 40), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", Round(bg, null, 8));
        var l = new Label { Text = skill.Length >= 2 ? skill[..2] : skill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        var bold = GameFont("Bold"); if (bold != null) l.AddThemeFontOverride("font", bold);
        l.AddThemeFontSizeOverride("font_size", 14); l.AddThemeColorOverride("font_color", fg);
        p.AddChild(l); return p;
    }

    /// <summary>One step of the queue: skill badge, name, goal, state, a progress bar and what is left.</summary>
    private PanelContainer StepCard(QueueEntry entry, int n, string? product, string when, string left, SkillTarget? tgt, bool child = false)
    {
        var (word, col) = entry.State switch
        {
            EntryState.Running => ("Running", Gold), EntryState.Done => ("Done", Green), EntryState.Failed => ("Failed", Salmon),
            EntryState.Skipped => ("Skipped", Muted), _ => ("Waiting", Muted),
        };
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 12);
        if (child) row.AddChild(new Control { CustomMinimumSize = new Vector2(18, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        row.AddChild(Grip()); row.AddChild(Badge(entry.Skill));
        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore }; mid.AddThemeConstantOverride("separation", 4);
        var l1 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l1.AddThemeConstantOverride("separation", 8);
        var name = new Label { Text = $"{n}. {entry.TargetName}", MouseFilter = Control.MouseFilterEnum.Ignore };
        var bold = GameFont("Bold"); if (bold != null) name.AddThemeFontOverride("font", bold);
        name.AddThemeFontSizeOverride("font_size", 15);
        var chip = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        chip.AddThemeStyleboxOverride("panel", Round(new Color(0.23f, 0.20f, 0.16f), null, 10, 0));
        var chipBox = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var side in new[] { "left", "right" }) chipBox.AddThemeConstantOverride($"margin_{side}", 9);
        var chipLbl = new Label { Text = entry.Describe(product), MouseFilter = Control.MouseFilterEnum.Ignore }; chipLbl.AddThemeFontSizeOverride("font_size", 12);
        chipBox.AddChild(chipLbl); chip.AddChild(chipBox);
        var st = new Label { Text = word, MouseFilter = Control.MouseFilterEnum.Ignore }; st.AddThemeColorOverride("font_color", col); st.AddThemeFontSizeOverride("font_size", 12); if (bold != null) st.AddThemeFontOverride("font", bold);
        l1.AddChild(name); l1.AddChild(chip); l1.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore }); l1.AddChild(st);
        mid.AddChild(l1);
        var l2 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l2.AddThemeConstantOverride("separation", 10);
        var bar = Bar(7); bar.Value = _runner.FractionFor(entry, tgt);
        BarColor(bar, entry.State == EntryState.Failed ? new Color(0.77f, 0.38f, 0.29f) : entry.State == EntryState.Done ? new Color(0.37f, 0.68f, 0.35f) : Gold);
        var prog = entry.State == EntryState.Running ? _runner.Progress : entry.State == EntryState.Done ? entry.Note : "";
        var right = new Label { Text = (prog + (left != "" ? (prog != "" ? "  ·  " : "") + left + " left" : "")).Trim(), HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(130, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        right.AddThemeColorOverride("font_color", Muted); right.AddThemeFontSizeOverride("font_size", 12);
        l2.AddChild(bar); l2.AddChild(right); mid.AddChild(l2);
        var extra = new List<string>();
        if (when != "") extra.Add(when);
        if (entry.Loadout != "") extra.Add("loadout " + entry.LoadoutName);
        if (entry.Extra.Count > 0) extra.Add("+" + entry.Extra.Count + " more goal" + (entry.Extra.Count == 1 ? "" : "s"));
        if (extra.Count > 0) { var xl = new Label { Text = string.Join("  ·  ", extra), MouseFilter = Control.MouseFilterEnum.Ignore }; xl.AddThemeColorOverride("font_color", Muted); xl.AddThemeFontSizeOverride("font_size", 12); mid.AddChild(xl); }
        if (entry.Note != "" && entry.State is not EntryState.Done)
        {
            var nl = new Label { Text = entry.Note, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
            nl.AddThemeColorOverride("font_color", entry.State == EntryState.Failed ? Salmon : Muted); nl.AddThemeFontSizeOverride("font_size", 12); mid.AddChild(nl);
        }
        row.AddChild(mid);
        var gs = _ctx.GameStyle;
        if (entry.State is EntryState.Failed or EntryState.Skipped)
        {
            var retry = gs.Button(new Button { Text = "Retry", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Try this step again" });
            retry.Modulate = new Color(1f, 0.85f, 0.5f);
            retry.Pressed += () => { entry.State = EntryState.Pending; entry.Note = ""; _model.Touch(); if (_runner.State != RunnerState.Running) { PrepareRestart(); _runner.Start(); } };
            row.AddChild(retry);
        }
        else if (entry.State == EntryState.Pending && !entry.IsKeep())
        {
            var go = gs.Button(new Button { Text = "Run", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Run from here: skip the steps before, start this one and carry on" });
            go.Pressed += () => _runner.RunFrom(entry); row.AddChild(go);
        }
        var del = gs.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Remove this step" });
        del.Pressed += () => { var snap = _model.SnapshotFile(); if (_runner.Current == entry) _runner.Pause(); _selected.Remove(entry); _model.Remove(entry); ShowToast($"Removed '{entry.TargetName}'.", snap); };
        row.AddChild(del);

        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        bool sel = _selected.Contains(entry);
        var bg = entry.State == EntryState.Running ? new Color(0.14f, 0.12f, 0.07f, 0.95f) : new Color(0.05f, 0.05f, 0.05f, 0.85f);
        var border = sel ? new Color(0.93f, 0.84f, 0.6f) : entry.State == EntryState.Failed ? new Color(0.55f, 0.29f, 0.23f) : entry.State == EntryState.Running ? new Color(0.55f, 0.43f, 0.18f) : new Color(0.22f, 0.22f, 0.22f);
        var sb = Round(bg, border, 6, 0); sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 8; sb.ContentMarginBottom = 8;
        if (sel) sb.SetBorderWidthAll(2);
        card.AddThemeStyleboxOverride("panel", sb);
        if (entry.State is EntryState.Done or EntryState.Skipped) card.Modulate = new Color(1, 1, 1, 0.72f);
        card.AddChild(row);
        card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } mb) SelectClick(entry, mb.CtrlPressed || mb.MetaPressed, mb.ShiftPressed); };
        return card;
    }

    /// <summary>Six small dots (2 x 3): the "grab here" mark. Drawn, so it does not depend on the font having a grip glyph.</summary>
    private static Control Grip()
    {
        var g = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Pass, MouseDefaultCursorShape = Control.CursorShape.Drag, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        g.AddThemeConstantOverride("h_separation", 3); g.AddThemeConstantOverride("v_separation", 3);
        for (int i = 0; i < 6; i++) g.AddChild(new ColorRect { Color = new Color(0.93f, 0.84f, 0.6f, 0.7f), CustomMinimumSize = new Vector2(3, 3), MouseFilter = Control.MouseFilterEnum.Ignore });
        return g;
    }

    private ScrollContainer _scroll = null!;
    private string? _dropGroup;   // the group the hovered spot belongs to ("" = outside any group); null = no hint
    private bool _dragActive;
    private List<QueueEntry> _dragSet = new();
    private PanelContainer? _ghost;
    private int _ghostVersion;
    private readonly Dictionary<QueueEntry, Control> _cardOf = new();
    private readonly HashSet<string> _collapsed = new();
    private readonly List<(Control Head, List<QueueEntry> Members)> _heads = new();
    private readonly Dictionary<QueueEntry, string> _rowText = new();

    private Variant StartDrag(QueueEntry entry, PanelContainer card)
    {
        if (!_selected.Contains(entry)) { _selected.Clear(); _selected.Add(entry); _anchor = entry; }
        _dragSet = _model.Entries.Where(_selected.Contains).ToList(); _dropGroup = null;
        int n = _dragSet.Count;
        // no cursor tag: the gap in the list already shows what is being moved (Godot needs a preview control to hide its default one)
        card.SetDragPreview(new Control { MouseFilter = Control.MouseFilterEnum.Ignore });

        // the dragged cards leave the list; a gap of the same size takes their place and follows the cursor
        var cards = _dragSet.Where(_cardOf.ContainsKey).Select(e => _cardOf[e]).ToList();
        float h = cards.Sum(c => c.Size.Y) + 5 * Math.Max(0, cards.Count - 1);
        var gap = new StyleBoxFlat { BgColor = new Color(1f, 0.82f, 0.3f, 0.10f), BorderColor = new Color(1f, 0.82f, 0.3f, 0.8f), CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3 };
        gap.SetBorderWidthAll(2);
        _ghost = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, h) };
        _ghost.AddThemeStyleboxOverride("panel", gap);
        // the gap shows what is being moved as copies of the cards themselves (a whole group shows its header too)
        var gv = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0.92f) }; gv.AddThemeConstantOverride("separation", 5);
        void AddCopy(Control src)
        {
            if (src.Size.Y < 1) return;
            var copy = (Control)src.Duplicate(0);
            copy.Visible = true; copy.CustomMinimumSize = new Vector2(0, src.Size.Y); copy.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            void Quiet(Node n) { if (n is Control c) c.MouseFilter = Control.MouseFilterEnum.Ignore; foreach (var k in n.GetChildren()) Quiet(k); }
            Quiet(copy); gv.AddChild(copy);
        }
        foreach (var (head, members) in _heads) if (members.All(_dragSet.Contains) && head.Visible) AddCopy(head);
        foreach (var c in cards) AddCopy(c);
        _ghost.AddChild(gv);
        _ghost.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; GhostIntent(p.Y < (_ghost?.Size.Y ?? 0) / 2); return true; }), Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _rows.AddChild(_ghost); _rows.MoveChild(_ghost, cards.Count > 0 ? cards[0].GetIndex() : 0);
        foreach (var c in cards) c.Visible = false;
        foreach (var (head, members) in _heads) if (members.All(_dragSet.Contains)) head.Visible = false;
        var edgeCan = Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; EdgeDrop(); return true; });
        _rows.SetDragForwarding(default, edgeCan, Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _scroll.SetDragForwarding(default, edgeCan, Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _dragActive = true;
        _ = EndDragWatch();
        return Variant.From(0);
    }

    /// <summary>Move the gap next to the hovered card and slide the other cards to their new places.</summary>
    private async void PlaceGhost(Control over, bool before)
    {
        if (_ghost == null || over == _ghost || !over.Visible) return;
        _dropGroup = _cardOf.FirstOrDefault(kv => kv.Value == over).Key?.GroupId ?? "";
        int ci = over.GetIndex(), gi = _ghost.GetIndex();
        int to = (before ? ci : ci + 1); if (gi < ci) to--;
        if (to == gi) return;
        var old = _rows.GetChildren().OfType<Control>().Where(c => c.Visible).ToDictionary(c => c, c => c.Position.Y);
        int version = ++_ghostVersion;
        _rows.MoveChild(_ghost, to);
        await _rows.ToSignal((SceneTree)Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
        if (version != _ghostVersion) return;
        foreach (var (c, oldY) in old)
        {
            if (!GodotObject.IsInstanceValid(c)) continue;
            float newY = c.Position.Y; if (Math.Abs(oldY - newY) < 1) continue;
            c.Position = new Vector2(c.Position.X, oldY);
            var tw = c.CreateTween(); tw.TweenProperty(c, "position:y", newY, 0.14).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
    }

    private void CommitDrag()
    {
        if (!_dragActive || _ghost == null) return;
        var entryCards = _cardOf.Values.ToHashSet(); var dragCards = _dragSet.Where(_cardOf.ContainsKey).Select(e => _cardOf[e]).ToHashSet();
        int at = _rows.GetChildren().OfType<Control>().TakeWhile(c => c != _ghost).Count(c => entryCards.Contains(c) && !dragCards.Contains(c));
        var set = _dragSet; _dragActive = false; _ghost = null;
        _model.MoveToIndex(set, at, _dropGroup);
        Rebuild();
    }



    /// <summary>Hovering the gap itself: its upper half belongs to what is above it, its lower half to what is below it (so the bottom of an expanded last group can be left).</summary>
    private void GhostIntent(bool upper)
    {
        if (_ghost == null) return;
        var cs = _rows.GetChildren().OfType<Control>().Where(c => c.Visible && c.Name != "tqPad").ToList(); int gi = cs.IndexOf(_ghost); if (gi < 0) return;
        string GroupOf(Control? c, bool below)
        {
            if (c == null) return "";
            var e = _cardOf.FirstOrDefault(kv => kv.Value == c).Key; if (e != null) return e.GroupId;
            var h = _heads.FirstOrDefault(x => x.Head == c);
            if (h.Members != null && !below && !_collapsed.Contains(h.Members[0].GroupId)) return h.Members[0].GroupId;   // right under an open group's header = inside it
            return "";
        }
        _dropGroup = upper ? GroupOf(gi > 0 ? cs[gi - 1] : null, false) : GroupOf(gi + 1 < cs.Count ? cs[gi + 1] : null, true);
    }

    /// <summary>While dragging: above the first card / below the last card puts the gap at the very top / bottom.</summary>
    private void EdgeDrop(bool forceEnd = false)
    {
        if (_ghost == null) return;
        var cs = _rows.GetChildren().OfType<Control>().Where(c => c.Visible && c != _ghost && c.Name != "tqPad").ToList(); if (cs.Count == 0) return;
        float my = _rows.GetGlobalMousePosition().Y;
        var first = cs[0]; var last = cs[^1];
        if (forceEnd) { PlaceGhost(last, false); _dropGroup = ""; }
        else if (my < first.GetGlobalRect().GetCenter().Y) { PlaceGhost(first, true); _dropGroup = ""; }
        else if (my > last.GetGlobalRect().GetCenter().Y) { PlaceGhost(last, false); _dropGroup = ""; }
    }

    /// <summary>While dragging: near the top or bottom edge of the list it scrolls, so every place can be reached.</summary>
    private void DragAutoScroll()
    {
        if (_scroll == null || !GodotObject.IsInstanceValid(_scroll)) return;
        var r = _scroll.GetGlobalRect(); var m = _scroll.GetGlobalMousePosition();
        if (m.X < r.Position.X || m.X > r.End.X) return;
        const float zone = 60f; int step = 0;
        if (m.Y < r.Position.Y + zone) step = -(int)Math.Clamp((r.Position.Y + zone - m.Y) / 4f + 4, 4, 28);
        else if (m.Y > r.End.Y - zone) step = (int)Math.Clamp((m.Y - (r.End.Y - zone)) / 4f + 4, 4, 28);
        if (step == 0) return;
        _scroll.ScrollVertical += step;
        EdgeDrop();
    }

    /// <summary>When the drag ends without a drop (or after one) redraw the list so nothing stays hidden.</summary>
    private bool _peek;
    private async System.Threading.Tasks.Task EndDragWatch()
    {
        if (_peek) return;
        var tree = (SceneTree)Engine.GetMainLoop();
        await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 7200 && GodotObject.IsInstanceValid(_rows) && _rows.GetViewport().GuiIsDragging(); i++) { await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame); if (_dragActive) DragAutoScroll(); }
        _dragActive = false; _ghost = null;
        if (GodotObject.IsInstanceValid(_rows)) Rebuild();
    }

    private void SelectClick(QueueEntry e, bool toggle, bool range)
    {
        if (range && _anchor != null && _model.Entries.Contains(_anchor))
        {
            int a = _model.Entries.IndexOf(_anchor), b = _model.Entries.IndexOf(e);
            if (!toggle) _selected.Clear();
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) _selected.Add(_model.Entries[i]);
        }
        else if (toggle) { if (!_selected.Remove(e)) _selected.Add(e); _anchor = e; }
        else { bool only = _selected.Count == 1 && _selected.Contains(e); _selected.Clear(); if (!only) _selected.Add(e); _anchor = e; }
        Rebuild();
    }

    public void DevSelect(List<int> idx) { _selected.Clear(); foreach (var i in idx) _selected.Add(_model.Entries[i]); Rebuild(); }

    private void RemoveSelected()
    {
        if (_selected.Count == 0) return;
        var snap = _model.SnapshotFile(); int cnt = _selected.Count;
        if (_runner.Current != null && _selected.Contains(_runner.Current)) _runner.Pause();
        _model.RemoveMany(_selected); _selected.Clear(); Rebuild();
        ShowToast($"Removed {cnt} step{(cnt == 1 ? "" : "s")}.", snap);
    }

    private void FillSaved(string? select = null)
    {
        foreach (var c in _savedRows.GetChildren()) { _savedRows.RemoveChild(c); c.QueueFree(); }
        var names = Saved.Names.ToList();
        if (names.Count == 0) _savedRows.AddChild(new Label { Text = "  Nothing saved yet. Name your queue on the right and press Save." });
        var bold = GameFont("Bold");
        foreach (var n in names)
        {
            var name = n; var q = Saved.Items[name];
            int steps = q.Entries.Count, kept = q.Entries.Count(e => e.IsKeep());
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; info.AddThemeConstantOverride("separation", 2);
            var nl = new Label { Text = name, ClipText = true }; if (bold != null) nl.AddThemeFontOverride("font", bold); nl.AddThemeFontSizeOverride("font_size", 15);
            var dl = new Label { Text = $"{steps} step{(steps == 1 ? "" : "s")}" + (kept > 0 ? $"  ·  {kept} kept stocked" : "") }; dl.AddThemeColorOverride("font_color", Muted); dl.AddThemeFontSizeOverride("font_size", 12);
            info.AddChild(nl); info.AddChild(dl);
            var load = _ctx.GameStyle.Button(new Button { Text = "Load", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Replace the queue with this one" }); load.Pressed += () => LoadSavedNamed(name);
            var del = _ctx.GameStyle.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Delete this saved queue" }); del.Pressed += () => { Saved.Delete(name); FillSaved(); _msg.Text = $"Deleted '{name}'."; };
            row.AddChild(info); row.AddChild(load); row.AddChild(del); _savedRows.AddChild(Card(row));
        }
    }

    private void SaveCurrent()
    {
        var name = _saveName.Text.Trim();
        if (name == "") { _msg.Text = "Type a name to save the queue under."; return; }
        Saved.Save(name); FillSaved(name); _msg.Text = $"Saved as '{name}'.";
    }

    private void LoadSavedNamed(string name)
    {
        var snap = _model.SnapshotFile();
        if (_runner.State == RunnerState.Running) _runner.Pause();
        if (Saved.Load(name)) { _selected.Clear(); ShowToast($"Loaded '{name}' (replaced the queue; press Start).", snap); }
        else _msg.Text = "That queue no longer exists.";
    }

    /// <summary>Show or add the steps that make the picked item.</summary>
    public string RunPlan(Game g, string itemId, int qty, bool add)
    {
        if (_targets.Count == 0) _targets = Skills.All(g);
        var r = Planner.Plan(g, _targets, itemId, qty);
        var item0 = g.Data.TryGetObject<GamesByMalcs.Melvor2.Data.Items.Item>(itemId, out var it0) && it0 != null ? it0.DisplayName.ToString() : itemId;
        var text = r.Lines.Count == 0 ? "No steps needed." : string.Join("\n", r.Lines.Select((l, i) => $"{i + 1}. {l}"));
        if (r.Missing.Count > 0) text += "\nCannot make: " + string.Join("; ", r.Missing);
        if (!add || r.Steps.Count == 0) return text;
        if (r.Steps.Count > 1) { var gid = Guid.NewGuid().ToString("N")[..8]; foreach (var st in r.Steps) { st.GroupId = gid; st.GroupName = $"{item0}  ·  make {qty:N0}"; } }
        _model.InsertAfter(null, r.Steps); _selected.Clear(); foreach (var e in r.Steps) _selected.Add(e); Rebuild();
        return $"Added {r.Steps.Count} step(s):\n{text}";
    }

    public string DevMetrics() => _panel == null ? "none" : $"panel size={_panel.Size} min={_panel.GetCombinedMinimumSize()} want={_size} footer={_footer.GetCombinedMinimumSize()} toast={_toast.GetCombinedMinimumSize()} rows={_rows.GetCombinedMinimumSize()} pane={_addBox.GetCombinedMinimumSize()} edit={_editBox.GetCombinedMinimumSize()}";
    public string DevUndo() { if (_undoSnap == null) return "nothing to undo"; UndoLast(); return "undone"; }
    public void DevGroup() { _model.Group(_selected); }
    public void DevUngroup() { var g = _selected.FirstOrDefault()?.GroupId ?? ""; if (g != "") _model.Ungroup(_model.Entries.Where(e => e.GroupId == g).ToList()); }
    public void DevRename(string name) { var g = _selected.FirstOrDefault()?.GroupId ?? ""; if (g != "") _model.RenameGroup(g, name); }
    public string DevFold() { var g = _model.Entries.FirstOrDefault(e => e.GroupId != "")?.GroupId; if (g == null) return "no group"; if (!_collapsed.Remove(g)) _collapsed.Add(g); Rebuild(); return _collapsed.Contains(g) ? "folded" : "unfolded"; }

    /// <summary>Dev: fill the add form. Args: skill|target|rule|value|when|whenValue|ingredients(on/off). Returns the preview.</summary>
    public string DevForm(string spec, bool press)
    {
        Ensure(); if (_targets.Count == 0 && _ctx.CurrentGame is Game g0) _targets = Skills.All(g0);
        _selected.Clear(); Rebuild();
        var a = spec.Split('|');
        int si = Array.IndexOf(Skills.Names.ToArray(), a[0]); if (si < 0) return "no skill " + a[0];
        _skill.Select(si); FillTargets();
        int ti = _shownTargets.FindIndex(t => t.Name.Equals(a[1], StringComparison.OrdinalIgnoreCase)); if (ti < 0) return "no target " + a[1] + " in " + string.Join(", ", _shownTargets.Select(t => t.Name));
        _target.Select(ti); _pendingGoals.Clear(); FillRules();
        int ri = _shownRules.FindIndex(r => r.Rule.ToString().Equals(a[2], StringComparison.OrdinalIgnoreCase)); if (ri < 0) return "no rule " + a[2] + " in " + string.Join(", ", _shownRules.Select(r => r.Rule));
        _rule.Select(ri); _value.Value = double.Parse(a[3]);
        int wi = Array.FindIndex(Whens, w => w.When.ToString().Equals(a.Length > 4 ? a[4] : "Always", StringComparison.OrdinalIgnoreCase)); _when.Select(Math.Max(0, wi));
        if (a.Length > 5) _whenValue.Value = double.Parse(a[5]);
        _ingr.ButtonPressed = a.Length <= 6 || a[6] != "off"; _ingr.EmitSignal(BaseButton.SignalName.Toggled, _ingr.ButtonPressed);
        RefreshForm();
        var text = _previewLbl.Text + "\n[button: " + _addStepBtn.Text + "]";
        if (press) { AddEntry(); text += "\n" + _msg.Text; }
        return text;
    }

    /// <summary>Dev: the drag logic without a mouse. Moves step a (1-based) before/after step b, or before the first plan header when b is "h".</summary>
    public string DevMove(string a, string b, bool before)
    {
        if (!Visible) return "window not showing";
        int ia = int.Parse(a) - 1; if (ia < 0 || ia >= _model.Entries.Count) return "no such step";
        var e = _model.Entries[ia]; if (!_cardOf.TryGetValue(e, out var card)) return "no card";
        Control over;
        if (b == "h") { if (_heads.Count == 0) return "no header"; over = _heads[0].Head; }
        else { int ib = int.Parse(b) - 1; if (ib < 0 || ib >= _model.Entries.Count || !_cardOf.TryGetValue(_model.Entries[ib], out over!)) return "no such target"; }
        if (!_selected.Contains(e)) { _selected.Clear(); _selected.Add(e); }
        StartDrag(e, (PanelContainer)card); PlaceGhost(over, before); CommitDrag();
        return string.Join(" | ", _model.Entries.Select((x, i) => $"{i + 1}.{x.TargetName}"));
    }

    /// <summary>Dev: perform a real mouse drag from row a to row b (1-based) with synthetic events.</summary>
    public string DevDrag(int a, int b, bool hold = false)
    {
        var cards = _rows.GetChildren().OfType<Control>().ToList();
        if (a < 1 || b < 1 || a > cards.Count || b > cards.Count) return "no such row";
        if (!Visible || !_rows.IsVisibleInTree()) return "window not showing";
        _ = DragAsync(cards[a - 1], cards[b - 1], hold); return "dragging";
    }

    public string DevPeek(int a) { if (!Visible) return "window not showing"; var e = _model.Entries[a - 1]; if (!_cardOf.TryGetValue(e, out var card)) return "no card"; _peek = true; StartDrag(e, (PanelContainer)card); if (_ghost != null && _cardOf.TryGetValue(_model.Entries[3], out var last)) PlaceGhost(last, false); return "peeking"; }
    public string DevPeekAtEnd() { if (_ghost == null) return "no drag"; var last = _rows.GetChildren().OfType<Control>().Last(c => c.Visible && c != _ghost && c.Name != "tqPad"); PlaceGhost(last, false); _scroll.CallDeferred("set_v_scroll", 99999); return "ghost at end"; }
    public string DevGhost(bool upper) { GhostIntent(upper); return "intent=" + (_dropGroup ?? "null"); }
    public void DevPeekCommit() { _peek = false; CommitDrag(); }
    public void DevPeekEnd() { _peek = false; _dragActive = false; _ghost = null; Rebuild(); }
    private Vector2 _lastDragPos;
    public void DevDragEnd() { var vp = _rows.GetViewport(); vp.PushInput(new InputEventMouseButton { Position = _lastDragPos, GlobalPosition = _lastDragPos, ButtonIndex = MouseButton.Left, Pressed = false }, false); }
    private async System.Threading.Tasks.Task DragAsync(Control from, Control to, bool hold = false)
    {
        var tree = (SceneTree)Engine.GetMainLoop(); var vp = _rows.GetViewport();
        Vector2 C(Control c) => c.GetGlobalTransformWithCanvas() * new Vector2(60, c.Size.Y / 2);
        async System.Threading.Tasks.Task Frame() => await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        async System.Threading.Tasks.Task Move(Vector2 p) { vp.PushInput(new InputEventMouseMotion { Position = p, GlobalPosition = p, ButtonMask = MouseButtonMask.Left }, false); await Frame(); }
        var f = C(from); var t = C(to);
        vp.PushInput(new InputEventMouseMotion { Position = f, GlobalPosition = f }, false); await Frame();
        vp.PushInput(new InputEventMouseButton { Position = f, GlobalPosition = f, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left }, false); await Frame();
        for (int i = 1; i <= 10; i++) await Move(f.Lerp(t, i / 10f));
        _lastDragPos = t; if (hold) return;
        vp.PushInput(new InputEventMouseButton { Position = t, GlobalPosition = t, ButtonIndex = MouseButton.Left, Pressed = false }, false);
    }

    public void CopySteps()
    {
        var steps = _model.Entries.Where(_selected.Contains).ToList();
        if (steps.Count == 0) { _msg.Text = "Select the steps to copy first."; return; }
        DisplayServer.ClipboardSet(SavedQueues.EncodeSteps(steps)); _msg.Text = $"Copied {steps.Count} step(s). Use Paste here or in another queue.";
    }

    public void PasteSteps()
    {
        var f = SavedQueues.Parse(DisplayServer.ClipboardGet(), out var why);
        if (f == null) { _msg.Text = why; return; }
        if (f.Entries.Count == 0) { _msg.Text = "The clipboard code has no steps."; return; }
        var anchor = _model.Entries.LastOrDefault(_selected.Contains);
        var snapP = _model.SnapshotFile();
        var added = f.Entries; QueueModel.RemapGroups(added); _model.InsertAfter(anchor, added);
        _selected.Clear(); foreach (var e in added) _selected.Add(e); Rebuild();
        ShowToast($"Pasted {added.Count} step(s){(anchor == null ? " at the end" : " after the selection")}.", snapP);
    }

    private void CopyCode()
    {
        var code = Saved.ExportCode(); DisplayServer.ClipboardSet(code); _codeBox.Text = code;
        _msg.Text = $"Share code of the current queue copied to the clipboard ({code.Length:N0} characters).";
    }

    private void ImportCode()
    {
        var code = _codeBox.Text.Trim();
        if (code == "") code = DisplayServer.ClipboardGet().Trim();
        var name = _saveName.Text.Trim(); if (name == "") name = "Imported " + DateTime.Now.ToString("MM-dd HH:mm");
        if (!Saved.Import(code, name, out var why)) { _msg.Text = why; return; }
        FillSaved(name); _codeBox.Text = ""; _msg.Text = $"Imported as '{name}'. It is in the list on the left.";
    }

    private void AddGuard()
    {
        var kind = (GuardKind)_guardKind.Selected; int v = (int)_guardValue.Value;
        if (kind == GuardKind.HpBelow && v > 99) { _msg.Text = "HP percent must be 1-99."; return; }
        (string Id, string Name)? item = null;
        if (kind == GuardKind.ItemBelow)
        {
            if (_gItemPick.Selected < 0 || _gItemPick.Selected >= _gItemMatches.Count) { _msg.Text = "Search and pick the item to watch first."; return; }
            item = _gItemMatches[_gItemPick.Selected];
        }
        _msg.Text = "";
        _model.AddGuard(new Guard { Kind = kind, Value = v, SkipStep = _guardAct.Selected == 1, ItemId = item?.Id ?? "", ItemName = item?.Name ?? "" });
    }

    private void Rebuild()
    {
        if (_dragActive) { _dirty = true; return; }
        if (_rows.GetViewport()?.GuiGetFocusOwner() is LineEdit fe && _rows.IsAncestorOf(fe)) { _dirty = true; return; }   // renaming a group: leave the field alone until it loses focus
        _dirty = false; _cardOf.Clear();
        foreach (var c in _rows.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        if (_model.Entries.Count == 0) _rows.AddChild(new Label { Text = "Queue is empty. Use the Add form on the right to put something in it." });
        foreach (var c in _guardRows.GetChildren()) { _guardRows.RemoveChild(c); c.QueueFree(); }
        if (_model.Guards.Count == 0) _guardRows.AddChild(new Label { Text = "  No safety rules yet." });
        foreach (var gd in _model.Guards.ToList())
        {
            var g2 = gd; var grow = new HBoxContainer();
            var on = _ctx.GameStyle.Button(new Button { ToggleMode = true, ButtonPressed = g2.Enabled, Text = g2.Enabled ? "On" : "Off", Modulate = g2.Enabled ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.6f, 0.5f), CustomMinimumSize = new Vector2(48, 0) });
            on.Toggled += v => { g2.Enabled = v; _model.Touch(); };
            grow.AddChild(on);
            grow.AddChild(new Label { Text = g2.Verb() + " if " + g2.Describe() + ".", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(440, 0) });
            var del = _ctx.GameStyle.Button(new Button { Text = "✕" }); del.Pressed += () => _model.RemoveGuard(g2);
            grow.AddChild(del); _guardRows.AddChild(Card(grow));
        }
        _idleLabel.Text = _model.Idle == null ? "Nothing: your character stands still once the queue finishes." : $"Then do {_model.Idle.Skill}: {_model.Idle.TargetName}, and keep doing it.";
        _selected.RemoveWhere(x => !_model.Entries.Contains(x));
        UpdatePane(); RefreshFooter();
        _selLabel.Text = _selected.Count == 0 ? "Click a step to select (Ctrl/Shift for several)" : $"{_selected.Count} selected";
        int n = 0; _heads.Clear();
        var list = _model.Entries.ToList();
        for (int idx = 0; idx < list.Count; idx++)
        {
            var e = list[idx]; n++;
            var entry = e;
            // a run of two or more steps from one plan gets a header card above it and can be folded away
            int gs0 = idx, ge0 = idx;
            if (e.GroupId != "") { while (gs0 > 0 && list[gs0 - 1].GroupId == e.GroupId) gs0--; while (ge0 + 1 < list.Count && list[ge0 + 1].GroupId == e.GroupId) ge0++; }
            bool inGroup = e.GroupId != "";
            bool folded = inGroup && _collapsed.Contains(e.GroupId);
            if (inGroup && idx == gs0)
            {
                var members = list.GetRange(gs0, ge0 - gs0 + 1);
                var head = GroupHeader(members);
                _heads.Add((head, members)); _rows.AddChild(head);
            }
            var product = _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId)?.Product?.DisplayName.ToString();
            var tgt = _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId);
            var when = e.DescribeWhen(product);
            var est = _runner.Estimate(e, tgt);
            var left = est is double ms && e.IsOrdered() && e.State is EntryState.Pending or EntryState.Running && ms > 0 ? Pace.Format(ms) : "";
            _rowText[e] = $"{n}. {e.Skill}: {e.TargetName} — {e.Describe(product)}";
            var card = StepCard(entry, n, product, when, left, tgt, inGroup);
            if (folded) card.Visible = false;
            // drag a step: the rest slide apart to open a gap where it will land (a selected step drags the whole selection)
            _cardOf[entry] = card;
            card.SetDragForwarding(
                Callable.From<Vector2, Variant>(pos => StartDrag(entry, card)),
                Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; PlaceGhost(card, p.Y < card.Size.Y / 2); return true; }),
                Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
            _rows.AddChild(card);
        }
        // empty room under the last step: a drop here puts the dragged step at the very end, outside any group
        var pad = new Control { Name = "tqPad", CustomMinimumSize = new Vector2(0, 90), MouseFilter = Control.MouseFilterEnum.Pass };
        pad.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; EdgeDrop(true); return true; }), Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _rows.AddChild(pad);
    }

    private SkillTarget? TargetOf(QueueEntry e) => _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId);

    /// <summary>The card above a plan's steps: its name, how far along it is, the time left, fold/unfold, run and remove.</summary>
    private Control GroupHeader(List<QueueEntry> m)
    {
        var gs = _ctx.GameStyle; var gid = m[0].GroupId; bool folded = _collapsed.Contains(gid);
        int done = m.Count(x => x.State == EntryState.Done);
        double frac = m.Sum(x => _runner.FractionFor(x, TargetOf(x))) / m.Count;
        double total = 0; bool unknown = false;
        foreach (var x in m.Where(x => x.State is EntryState.Pending or EntryState.Running)) { if (_runner.Estimate(x, TargetOf(x)) is double ms) total += ms; else unknown = true; }
        bool keep = m[0].GroupKeep, off = m[0].GroupOff;
        var (word, col) = off ? ("Off", Muted) : keep ? (m.Any(x => x.State == EntryState.Running) ? ("Topping up", Gold) : ("Keeping stocked", Green)) : m.Any(x => x.State == EntryState.Running) ? ("Running", Gold) : m.Any(x => x.State == EntryState.Failed) ? ("Failed", Salmon) : done == m.Count ? ("Done", Green) : done > 0 ? ("Started", Gold) : ("Waiting", Muted);

        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
        var tog = gs.Button(new Button { Text = folded ? "▶" : "▼", CustomMinimumSize = new Vector2(34, 34), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = folded ? "Show the steps" : "Hide the steps" });
        tog.ButtonDown += () => { if (!_collapsed.Remove(gid)) _collapsed.Add(gid); _dirty = true; };   // on press, not release: the list can redraw in between and swallow the click
        row.AddChild(tog);
        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore }; mid.AddThemeConstantOverride("separation", 4);
        var l1 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l1.AddThemeConstantOverride("separation", 8);
        var name = new LineEdit { Text = m[0].GroupName == "" ? "Plan" : m[0].GroupName, Flat = true, SelectAllOnFocus = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0), TooltipText = "Click to rename the group" };
        var bold = GameFont("Bold"); if (bold != null) name.AddThemeFontOverride("font", bold); name.AddThemeFontSizeOverride("font_size", 15); name.AddThemeColorOverride("font_color", Gold);
        string gname0 = name.Text;
        void CommitName() { var t = name.Text.Trim(); if (t == "" || t == gname0) { name.Text = gname0; return; } gname0 = t; _model.RenameGroup(gid, t); }
        name.TextSubmitted += _ => { CommitName(); name.ReleaseFocus(); }; name.FocusExited += CommitName;
        var st = new Label { Text = word, MouseFilter = Control.MouseFilterEnum.Ignore }; st.AddThemeColorOverride("font_color", col); st.AddThemeFontSizeOverride("font_size", 12); if (bold != null) st.AddThemeFontOverride("font", bold);
        l1.AddChild(name); l1.AddChild(st); mid.AddChild(l1);
        var l2 = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; l2.AddThemeConstantOverride("separation", 10);
        var bar = Bar(7); bar.Visible = !keep; bar.Value = frac; BarColor(bar, done == m.Count ? new Color(0.37f, 0.68f, 0.35f) : Gold);
        var info = new Label { Text = keep ? $"{m.Count} step{(m.Count == 1 ? "" : "s")} kept stocked" : $"{done} of {m.Count} steps done" + (total > 0 ? $"  ·  {Pace.Format(total)}{(unknown ? "+" : "")} left" : ""), HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(190, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        info.AddThemeColorOverride("font_color", Muted); info.AddThemeFontSizeOverride("font_size", 12);
        l2.AddChild(bar); l2.AddChild(info); mid.AddChild(l2);
        row.AddChild(mid);
        var plus = gs.Button(new Button { Text = "+", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(34, 0), TooltipText = "Add a step to this group: fill in the Add form, then press its button" });
        plus.Pressed += () => { _addGroup = gid; _selected.Clear(); ShowTab(0); Rebuild(); _msg.Text = $"The next step you add goes into \"{m[0].GroupName}\"."; }; row.AddChild(plus);
        var mode = gs.Button(new Button { Text = "Keep stocked", ToggleMode = true, ButtonPressed = keep, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = "Off: the steps run once, in order.\nOn: the steps are not run in order. Whenever one of them is needed (you own less than its \"only if\" amount) the queue does it until its goal is met, then carries on." });
        if (keep) mode.Modulate = new Color(0.6f, 1f, 0.6f);
        mode.Toggled += on => { _model.SetGroupKeep(gid, on); if (on) _runner.WakeIfWaiting(); }; row.AddChild(mode);
        var onb = gs.Button(new Button { Text = off ? "Off" : "On", ToggleMode = true, ButtonPressed = !off, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(46, 0),
            Modulate = off ? new Color(1f, 0.6f, 0.5f) : new Color(0.6f, 1f, 0.6f), TooltipText = off ? "This group is switched off. Click to switch it on." : "This group is on. Click to switch it off." });
        onb.Toggled += on => { _model.SetGroupOff(gid, !on); if (on) _runner.WakeIfWaiting(); }; row.AddChild(onb);
        if (!keep && done < m.Count)
        {
            var first = m.First(x => x.State != EntryState.Done);
            var go = gs.Button(new Button { Text = "Run", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Run the plan from its first unfinished step" });
            go.Pressed += () => { PrepareRestart(); _runner.RunFrom(first); }; row.AddChild(go);
        }
        var ung = gs.Button(new Button { Text = "Ungroup", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Keep the steps, drop the group" });
        ung.Pressed += () => { var snap = _model.SnapshotFile(); _model.Ungroup(m); ShowToast("Ungrouped.", snap); }; row.AddChild(ung);
        var del = gs.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Remove the whole plan" });
        del.Pressed += () => { var snap = _model.SnapshotFile(); if (_runner.Current != null && m.Contains(_runner.Current)) _runner.Pause(); foreach (var x in m) _selected.Remove(x); _model.RemoveMany(m); ShowToast($"Removed the plan ({m.Count} steps).", snap); };
        row.AddChild(del);

        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        bool sel = m.All(_selected.Contains);
        var sb = Round(new Color(0.10f, 0.085f, 0.045f, 0.95f), sel ? new Color(0.93f, 0.84f, 0.6f) : new Color(0.50f, 0.40f, 0.18f), 6, 0);
        sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 8; sb.ContentMarginBottom = 8; if (sel) sb.SetBorderWidthAll(2);
        card.AddThemeStyleboxOverride("panel", sb); card.AddChild(row);
        card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) { bool same = _selected.Count == m.Count && m.All(_selected.Contains); _selected.Clear(); if (!same) foreach (var x in m) _selected.Add(x); _anchor = m[0]; Rebuild(); } };
        // dragging the header moves the whole plan; dropping something on it puts it before the plan
        card.SetDragForwarding(
            Callable.From<Vector2, Variant>(pos => { _selected.Clear(); foreach (var x in m) _selected.Add(x); _anchor = m[0]; return StartDrag(m[0], card); }),
            Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; PlaceGhost(card, true); return true; }),
            Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        return card;
    }
}
