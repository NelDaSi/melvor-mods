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
    public SavedQueues Saved { get; }
    private LineEdit _saveName = null!, _codeBox = null!;
    private OptionButton _savedPick = null!;
    private VBoxContainer _intrRows = null!, _guardRows = null!;
    private OptionButton _guardKind = null!;
    private SpinBox _guardValue = null!;
    private SpinBox _intrBelow = null!, _intrRefill = null!;
    private SpinBox _value = null!, _planQty = null!;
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

    private static readonly (RuleType Rule, string Label)[] Rules =
    {
        (RuleType.Gain, "gain N of its item"), (RuleType.OwnAtLeast, "until you own N of its item"),
        (RuleType.ItemAtLeast, "until you own N of the picked item"), (RuleType.Kills, "kill N enemies"), (RuleType.LevelReach, "until skill level N"), (RuleType.KnowledgeGain, "gain N knowledge"), (RuleType.Knowledge, "until constellation knowledge N"), (RuleType.Nodes, "until N minor nodes available"), (RuleType.Minutes, "for N minutes"), (RuleType.Forever, "until stopped"),
    };

    private static readonly (WhenType When, string Label)[] Whens =
    {
        (WhenType.Always, "always"), (WhenType.ProductBelow, "only if you own fewer than N of its item"), (WhenType.ProductAtLeast, "only if you own at least N of its item"),
        (WhenType.ItemBelow, "only if you own fewer than N of the picked item"), (WhenType.ItemAtLeast, "only if you own at least N of the picked item"), (WhenType.LevelBelow, "only if skill level is below N"), (WhenType.LevelAtLeast, "only if skill level is at least N"),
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
        UpdateHeader();
        if (_targets.Count == 0 && _ctx.CurrentGame != null) LoadTargets();
    }

    private void LoadTargets()
    {
        _targets = _ctx.CurrentGame is Game g ? Skills.All(g) : new();
        FillTargets();
    }

    private void FillTargets()
    {
        _target.Clear(); _shownTargets = _targets.Where(t => t.Unlocked && t.Skill == Skills.Names[Math.Max(0, _skill.Selected)]).ToList();
        foreach (var t in _shownTargets) _target.AddItem(t.Name);
        FillRules();
    }

    /// <summary>Item-count rules only make sense for targets that yield one item (not fishing spots).</summary>
    private void FillRules()
    {
        var t = _target.Selected >= 0 && _target.Selected < _shownTargets.Count ? _shownTargets[_target.Selected] : null;
        if (t?.Instant != null) { _shownRules = new() { (RuleType.Once, t.NeedsItem && t.Skill == "Sell" ? "sell (value = keep this many)" : "once") }; _rule.Clear(); _rule.AddItem(_shownRules[0].Label); return; }
        _shownRules = Rules.Where(r => r.Rule is RuleType.Knowledge or RuleType.Nodes or RuleType.KnowledgeGain ? t?.Knowledge != null : r.Rule == RuleType.Kills ? t?.IsCombat == true : r.Rule == RuleType.LevelReach ? t?.IsCombat != true : t?.Product != null || r.Rule is RuleType.Minutes or RuleType.Forever or RuleType.ItemAtLeast).ToList();
        _rule.Clear();
        foreach (var r in _shownRules) _rule.AddItem(r.Label);
    }

    // ---- resizing: a handle in the bottom-right corner; the window is centred, so each pixel the corner moves is two pixels of size
    private const float MinW = 720, MinH = 560;
    private Vector2 _size = new(MinW, MinH);
    private string SizePath => System.IO.Path.Combine(_ctx.DataDirectory, "window.json");

    private void LoadSize()
    {
        try { if (System.IO.File.Exists(SizePath)) { var a = System.Text.Json.JsonSerializer.Deserialize<float[]>(System.IO.File.ReadAllText(SizePath)); if (a is { Length: 2 }) _size = new(a[0], a[1]); } } catch { }
    }

    private void SaveSize() { try { System.IO.File.WriteAllText(SizePath, System.Text.Json.JsonSerializer.Serialize(new[] { _size.X, _size.Y })); } catch { } }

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
        var loop = gs.Button(new Button { ToggleMode = true, ButtonPressed = _model.Loop, CustomMinimumSize = new Vector2(0, 40) });
        void ShowLoop() { loop.Text = _model.Loop ? "Repeat: on" : "Repeat: off"; loop.Modulate = _model.Loop ? new Color(0.6f, 1f, 0.6f) : Colors.White; }
        ShowLoop();
        loop.Toggled += on => { _model.Loop = on; ShowLoop(); _model.Touch(); };
        var more = gs.Button(new MenuButton { Text = "⋯", CustomMinimumSize = new Vector2(40, 40), TooltipText = "More actions" });
        var pop = more.GetPopup(); pop.AddItem("Reset all steps", 0); pop.AddItem("Clear finished steps", 1);
        pop.IdPressed += id => { if (id == 0) _model.ResetAll(); else _model.ClearFinished(); };
        var right = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; right.AddThemeConstantOverride("separation", 6);
        var rightRow = new HBoxContainer(); rightRow.AddThemeConstantOverride("separation", 6); rightRow.AddChild(loop); rightRow.AddChild(more);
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
        var queuePage = Page("Queue"); var addPage = Page("Add"); var rulesPage = Page("Rules"); var savedPage = Page("Saved");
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
        SelBtn("Duplicate", () => { var c = _model.Duplicate(_selected); _selected.Clear(); foreach (var e in c) _selected.Add(e); Rebuild(); });
        SelBtn("Copy", CopySteps);
        SelBtn("Paste", PasteSteps);
        SelBtn("Remove", () => RemoveSelected());
        queuePage.AddChild(sel);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _rows.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(_rows); queuePage.AddChild(scroll);

        // Add tab: what, an item, then what kind of thing to add
        queuePage.AddThemeConstantOverride("separation", 6);
        addPage.AddChild(Section("What to do"));
        var f1 = new HBoxContainer();
        _skill = gs.Button(new OptionButton()); foreach (var n in Skills.Names) _skill.AddItem(n);
        _skill.ItemSelected += _ => FillTargets();
        _target = gs.Button(new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(260, 0) });
        _target.ItemSelected += _ => { _pendingGoals.Clear(); ShowPending(); FillRules(); if (_loadoutPick != null) FillLoadouts(); };
        f1.AddChild(_skill); f1.AddChild(_target); addPage.AddChild(f1);
        var fi = new HBoxContainer();
        fi.AddChild(new Label { Text = "Item:" });
        _itemSearch = new LineEdit { PlaceholderText = "search any item (item rules, conditions, sell, equip)…", CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _itemSearch.TextChanged += FillItems;
        _itemPick = gs.Button(new OptionButton { CustomMinimumSize = new Vector2(200, 0) });
        fi.AddChild(_itemSearch); fi.AddChild(_itemPick); addPage.AddChild(fi);

        var fl = new HBoxContainer();
        fl.AddChild(new Label { Text = "Loadout (fights):" });
        _loadoutPick = gs.Button(new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        fl.AddChild(_loadoutPick); addPage.AddChild(fl);
        FillLoadouts();

        var modeBar = new HBoxContainer(); modeBar.AddThemeConstantOverride("separation", 4);
        var modeGroup = new ButtonGroup(); var forms = new List<Control>();
        void Mode(string title, Control form)
        {
            int idx = forms.Count; forms.Add(form);
            var b = gs.Button(new Button { Text = title, ToggleMode = true, ButtonGroup = modeGroup, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ButtonPressed = idx == 0 });
            b.Pressed += () => { for (int i = 0; i < forms.Count; i++) forms[i].Visible = i == idx; };
            modeBar.AddChild(b); form.Visible = idx == 0;
        }
        var stepForm = new VBoxContainer(); stepForm.AddThemeConstantOverride("separation", 8);
        var f2 = new HBoxContainer();
        _rule = gs.Button(new OptionButton());
        _value = new SpinBox { MinValue = 0, MaxValue = 100000000, Value = 100, Step = 1, CustomMinimumSize = new Vector2(120, 0) };
        var add = gs.Button(new Button { Text = "Add step" }); add.Pressed += AddEntry;
        var orBtn = gs.Button(new Button { Text = "+ or" }); orBtn.Pressed += AddOrGoal;
        var orClr = gs.Button(new Button { Text = "Clear goals" }); orClr.Pressed += () => { _pendingGoals.Clear(); ShowPending(); };
        _pendingLbl = new Label { Modulate = new Color(0.8f, 0.9f, 1f), AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false };
        f2.AddChild(new Label { Text = "Goal:" }); f2.AddChild(_rule); f2.AddChild(_value); f2.AddChild(orBtn); f2.AddChild(orClr); stepForm.AddChild(f2); stepForm.AddChild(_pendingLbl);
        var f3 = new HBoxContainer();
        _when = gs.Button(new OptionButton()); foreach (var w in Whens) _when.AddItem(w.Label);
        _whenValue = new SpinBox { MinValue = 1, MaxValue = 100000000, Value = 100, Step = 1, CustomMinimumSize = new Vector2(120, 0) };
        f3.AddChild(new Label { Text = "Only if:" }); f3.AddChild(_when); f3.AddChild(_whenValue); f3.AddChild(add); stepForm.AddChild(f3);

        var intrForm = new VBoxContainer(); intrForm.AddThemeConstantOverride("separation", 8);
        intrForm.AddChild(new Label { Text = "While the queue runs, if the picked item runs low, do the target above until it is refilled, then carry on.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(400, 0) });
        var f4 = new HBoxContainer();
        _intrBelow = new SpinBox { MinValue = 1, MaxValue = 100000000, Value = 100, Step = 1, CustomMinimumSize = new Vector2(110, 0) };
        _intrRefill = new SpinBox { MinValue = 1, MaxValue = 100000000, Value = 300, Step = 1, CustomMinimumSize = new Vector2(110, 0) };
        var addI = gs.Button(new Button { Text = "Add interrupt" }); addI.Pressed += AddInterrupt;
        f4.AddChild(new Label { Text = "If below" }); f4.AddChild(_intrBelow);
        f4.AddChild(new Label { Text = "refill to" }); f4.AddChild(_intrRefill); f4.AddChild(addI);
        intrForm.AddChild(f4);

        var guardForm = new VBoxContainer(); guardForm.AddThemeConstantOverride("separation", 8);
        guardForm.AddChild(new Label { Text = "Pauses the queue and stops the running action when tripped.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(400, 0) });
        var f5 = new HBoxContainer();
        _guardKind = gs.Button(new OptionButton()); _guardKind.AddItem("HP below % (combat)"); _guardKind.AddItem("Combat food below (count)"); _guardKind.AddItem("Picked item below (count)");
        _guardValue = new SpinBox { MinValue = 1, MaxValue = 100000000, Value = 30, Step = 1, CustomMinimumSize = new Vector2(110, 0) };
        var addG = gs.Button(new Button { Text = "Add safety rule" }); addG.Pressed += AddGuard;
        f5.AddChild(_guardKind); f5.AddChild(_guardValue); f5.AddChild(addG); guardForm.AddChild(f5);

        var planForm = new VBoxContainer(); planForm.AddThemeConstantOverride("separation", 8);
        planForm.AddChild(new Label { Text = "Pick the item you want in the Item row, set how many, and the queue gets the steps that make it: ingredients first (mining, smelting…), then the item. What you already own is used up first.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(400, 0) });
        var fp = new HBoxContainer();
        _planQty = new SpinBox { MinValue = 1, MaxValue = 1000000, Value = 10, Step = 1, CustomMinimumSize = new Vector2(120, 0) };
        var planPrev = gs.Button(new Button { Text = "Preview" }); planPrev.Pressed += () => PlanItem(false);
        var planAdd = gs.Button(new Button { Text = "Add plan" }); planAdd.Pressed += () => PlanItem(true);
        fp.AddChild(new Label { Text = "How many:" }); fp.AddChild(_planQty); fp.AddChild(planPrev); fp.AddChild(planAdd); planForm.AddChild(fp);

        Mode("Step", stepForm); Mode("Interrupt", intrForm); Mode("Safety rule", guardForm); Mode("Plan item", planForm);
        addPage.AddChild(Section("Add"));
        addPage.AddChild(modeBar); addPage.AddChild(stepForm); addPage.AddChild(intrForm); addPage.AddChild(guardForm); addPage.AddChild(planForm);

        // Rules tab: the interrupts and safety rules you have
        rulesPage.AddChild(Section("Interrupts"));
        _intrRows = new VBoxContainer(); _intrRows.AddThemeConstantOverride("separation", 4); rulesPage.AddChild(_intrRows);
        rulesPage.AddChild(Section("Safety rules"));
        _guardRows = new VBoxContainer(); _guardRows.AddThemeConstantOverride("separation", 4); rulesPage.AddChild(_guardRows);

        rulesPage.AddChild(Section("When the queue ends"));
        _idleLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(400, 0) };
        rulesPage.AddChild(Card(_idleLabel));
        var idleRow = new HBoxContainer(); idleRow.AddThemeConstantOverride("separation", 6);
        var idleSet = gs.Button(new Button { Text = "Use the target picked on the Add tab" }); idleSet.Pressed += SetIdle;
        var idleClear = gs.Button(new Button { Text = "Do nothing" }); idleClear.Pressed += () => { _model.Idle = null; _model.Touch(); };
        idleRow.AddChild(idleSet); idleRow.AddChild(idleClear); rulesPage.AddChild(idleRow);

        // Saved tab
        savedPage.AddChild(Section("Save the current queue"));
        var f6 = new HBoxContainer();
        _saveName = new LineEdit { PlaceholderText = "name…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var saveB = gs.Button(new Button { Text = "Save current" }); saveB.Pressed += SaveCurrent;
        f6.AddChild(_saveName); f6.AddChild(saveB); savedPage.AddChild(f6);
        savedPage.AddChild(Section("Saved queues"));
        var f6b = new HBoxContainer();
        _savedPick = gs.Button(new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(220, 0) });
        var loadB = gs.Button(new Button { Text = "Load" }); loadB.Pressed += LoadSaved;
        var delB = gs.Button(new Button { Text = "Delete" }); delB.Pressed += DeleteSaved;
        f6b.AddChild(_savedPick); f6b.AddChild(loadB); f6b.AddChild(delB); savedPage.AddChild(f6b);
        savedPage.AddChild(Section("Share codes"));
        var f7 = new HBoxContainer();
        var copyB = gs.Button(new Button { Text = "Copy code" }); copyB.Pressed += CopyCode;
        _codeBox = new LineEdit { PlaceholderText = "paste a TQ1: code here…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(220, 0) };
        var impB = gs.Button(new Button { Text = "Import" }); impB.Pressed += ImportCode;
        f7.AddChild(copyB); f7.AddChild(_codeBox); f7.AddChild(impB); savedPage.AddChild(f7);
        FillSaved();

        _msg = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(400, 0) };
        _msg.AddThemeColorOverride("font_color", new Color(1f, 0.6f, 0.3f));
        box.AddChild(_msg);
        var sizeRow = new HBoxContainer(); sizeRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); sizeRow.AddChild(ResizeHandle(holder));
        box.AddChild(sizeRow);
        ApplySize(holder, _size);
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

    private void AddEntry()
    {
        if (_target.Selected < 0 || _target.Selected >= _shownTargets.Count) return;
        var t = _shownTargets[_target.Selected];
        if (_shownRules.Count == 0) return;
        var rule = _shownRules[Math.Max(0, Math.Min(_rule.Selected, _shownRules.Count - 1))].Rule;
        var when = Whens[Math.Max(0, _when.Selected)].When;
        (string Id, string Name)? item = _itemPick.Selected >= 0 && _itemPick.Selected < _itemMatches.Count ? _itemMatches[_itemPick.Selected] : null;
        if ((rule == RuleType.ItemAtLeast || when is WhenType.ItemBelow or WhenType.ItemAtLeast) && item == null)
        { _msg.Text = "Search and pick an item first (the Item row)."; return; }
        if (t.NeedsItem && item == null) { _msg.Text = "Search and pick an item first (the Item row)."; return; }
        _msg.Text = "";
        var entry = new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.NeedsItem ? $"{(t.Skill == "Sell" ? "Sell" : t.Id == "equip" ? "Equip" : t.Id == "unequip" ? "Take off" : t.Id == "bait" ? "Bait" : "Food " + t.Id[5..])} {item!.Value.Name}" : t.Name, Rule = rule, Value = rule == RuleType.Once ? (int)_value.Value : Math.Max(1, (int)_value.Value), When = when, WhenValue = (int)_whenValue.Value, ItemId = item?.Id ?? "", ItemName = item?.Name ?? "" };
        if (_pendingGoals.Count > 0)
        {   // the goals gathered with "+ or" come first; the form's own goal is the last one
            var all = _pendingGoals.Concat(new[] { new Goal { Rule = rule, Value = (int)_value.Value, ItemId = rule == RuleType.ItemAtLeast ? item?.Id ?? "" : "", ItemName = rule == RuleType.ItemAtLeast ? item?.Name ?? "" : "" } }).ToList();
            entry.Rule = all[0].Rule; entry.Value = all[0].Value; entry.ItemId = all[0].ItemId != "" ? all[0].ItemId : entry.ItemId; entry.ItemName = all[0].ItemName != "" ? all[0].ItemName : entry.ItemName;
            entry.Extra = all.Skip(1).ToList(); _pendingGoals.Clear(); ShowPending();
        }
        if (t.IsCombat && _loadoutPick.Selected > 0 && _loadoutPick.Selected <= _loadouts.Count) { entry.Loadout = _loadouts[_loadoutPick.Selected - 1].Id; entry.LoadoutName = _loadouts[_loadoutPick.Selected - 1].Name; }
        _model.Add(entry);
        if (t.IsCombat && !_model.Guards.Any(x => x.Enabled && x.Kind == GuardKind.HpBelow))
        {   // fights get a safety net by default; remove it on the Rules tab if you don't want it
            _model.AddGuard(new Guard { Kind = GuardKind.HpBelow, Value = 40 });
            _msg.Text = "Added a safety rule: the queue stops if HP drops below 40% (see the Rules tab).";
        }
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
            _nowName.Text = running ? "Starting…" : _runner.State == RunnerState.Paused ? "Paused" : "Nothing running";
            _nowDetail.Text = ""; _nowBar.Value = 0;
        }
        _totalLine.Text = running ? TotalLeftLine() : _runner.Status is { Length: > 0 } and not "Idle" ? _runner.Status : $"{_model.Entries.Count} step{(_model.Entries.Count == 1 ? "" : "s")} in the queue. Press Start to run them.";
    }

    private string TotalLeftLine()
    {
        int open = _model.Entries.Count(e => e.State is EntryState.Pending or EntryState.Running);
        var left = TotalLeft().Trim().TrimStart('(').TrimEnd(')');
        return open == 0 ? _runner.Status : $"{(left == "" ? "" : "Whole queue done in " + left.Replace(" left", "") + "  ·  ")}{open} step{(open == 1 ? "" : "s")} left";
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
            if (e.State is not (EntryState.Pending or EntryState.Running)) continue;
            open++; var ms = _runner.Estimate(e, _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId));
            if (ms is double m) total += m; else unknown = true;
        }
        if (open == 0 || (total <= 0 && unknown)) return "";
        return $"   (about {Pace.Format(total)} left{(unknown ? " + more" : "")})";
    }

    private void SetIdle()
    {
        if (_target.Selected < 0 || _target.Selected >= _shownTargets.Count) { _msg.Text = "Pick a skill and target on the Add tab first."; return; }
        var t = _shownTargets[_target.Selected];
        if (t.Instant != null) { _msg.Text = "Pick something that keeps running (a skill action or a fight)."; return; }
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
    private PanelContainer StepCard(QueueEntry entry, int n, string? product, string when, string left, SkillTarget? tgt)
    {
        var (word, col) = entry.State switch
        {
            EntryState.Running => ("Running", Gold), EntryState.Done => ("Done", Green), EntryState.Failed => ("Failed", Salmon),
            EntryState.Skipped => ("Skipped", Muted), _ => ("Waiting", Muted),
        };
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 12);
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
        else if (entry.State == EntryState.Pending)
        {
            var go = gs.Button(new Button { Text = "Run", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Run from here: skip the steps before, start this one and carry on" });
            go.Pressed += () => _runner.RunFrom(entry); row.AddChild(go);
        }
        var del = gs.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Remove this step" });
        del.Pressed += () => { if (_runner.Current == entry) _runner.Pause(); _selected.Remove(entry); _model.Remove(entry); };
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

    private bool _dragActive;
    private List<QueueEntry> _dragSet = new();
    private PanelContainer? _ghost;
    private int _ghostVersion;
    private readonly Dictionary<QueueEntry, Control> _cardOf = new();
    private readonly Dictionary<QueueEntry, string> _rowText = new();

    private Variant StartDrag(QueueEntry entry, PanelContainer card)
    {
        if (!_selected.Contains(entry)) { _selected.Clear(); _selected.Add(entry); _anchor = entry; }
        _dragSet = _model.Entries.Where(_selected.Contains).ToList();
        int n = _dragSet.Count;
        // no cursor tag: the gap in the list already shows what is being moved (Godot needs a preview control to hide its default one)
        card.SetDragPreview(new Control { MouseFilter = Control.MouseFilterEnum.Ignore });

        // the dragged cards leave the list; a gap of the same size takes their place and follows the cursor
        var cards = _dragSet.Where(_cardOf.ContainsKey).Select(e => _cardOf[e]).ToList();
        float h = cards.Sum(c => c.Size.Y) + 5 * Math.Max(0, cards.Count - 1);
        var gap = new StyleBoxFlat { BgColor = new Color(1f, 0.82f, 0.3f, 0.10f), BorderColor = new Color(1f, 0.82f, 0.3f, 0.8f), CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 5, ContentMarginBottom = 5 };
        gap.SetBorderWidthAll(2);
        _ghost = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, h) };
        _ghost.AddThemeStyleboxOverride("panel", gap);
        // the gap shows what is being moved, in labels of the window itself (so the font is right)
        var gv = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; gv.AddThemeConstantOverride("separation", 5);
        foreach (var de in _dragSet)
        {
            var gr = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; gr.AddThemeConstantOverride("separation", 12);
            gr.AddChild(Grip());
            gr.AddChild(new Label { Text = _rowText.TryGetValue(de, out var rt) ? rt : de.TargetName, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(400, 0), Modulate = new Color(1f, 0.95f, 0.75f, 0.9f), MouseFilter = Control.MouseFilterEnum.Ignore });
            gv.AddChild(gr);
        }
        _ghost.AddChild(gv);
        _ghost.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>((p, d) => _dragActive && d.VariantType == Variant.Type.Int), Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _rows.AddChild(_ghost); _rows.MoveChild(_ghost, cards.Count > 0 ? cards[0].GetIndex() : 0);
        foreach (var c in cards) c.Visible = false;
        _rows.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>((p, d) => _dragActive && d.VariantType == Variant.Type.Int), Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
        _dragActive = true;
        _ = EndDragWatch();
        return Variant.From(0);
    }

    /// <summary>Move the gap next to the hovered card and slide the other cards to their new places.</summary>
    private async void PlaceGhost(Control over, bool before)
    {
        if (_ghost == null || over == _ghost || !over.Visible) return;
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
        int at = _rows.GetChildren().OfType<Control>().TakeWhile(c => c != _ghost).Count(c => c.Visible);
        var set = _dragSet; _dragActive = false; _ghost = null;
        _model.MoveToIndex(set, at);
        Rebuild();
    }

    /// <summary>When the drag ends without a drop (or after one) redraw the list so nothing stays hidden.</summary>
    private async System.Threading.Tasks.Task EndDragWatch()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 7200 && GodotObject.IsInstanceValid(_rows) && _rows.GetViewport().GuiIsDragging(); i++) await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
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
        if (_runner.Current != null && _selected.Contains(_runner.Current)) _runner.Pause();
        _model.RemoveMany(_selected); _selected.Clear(); Rebuild();
    }

    private void FillSaved(string? select = null)
    {
        _savedPick.Clear();
        var names = Saved.Names.ToList();
        foreach (var n in names) _savedPick.AddItem(n);
        if (names.Count > 0) _savedPick.Select(Math.Max(0, select == null ? 0 : names.IndexOf(select)));
    }

    private string? PickedSaved() => _savedPick.Selected >= 0 ? _savedPick.GetItemText(_savedPick.Selected) : null;

    private void SaveCurrent()
    {
        var name = _saveName.Text.Trim();
        if (name == "") { _msg.Text = "Type a name to save the queue under."; return; }
        Saved.Save(name); FillSaved(name); _msg.Text = $"Saved as '{name}'.";
    }

    private void LoadSaved()
    {
        var name = PickedSaved(); if (name == null) { _msg.Text = "No saved queue picked."; return; }
        if (_runner.State == RunnerState.Running) _runner.Pause();
        _msg.Text = Saved.Load(name) ? $"Loaded '{name}' (replaced the queue; press Start)." : "That queue no longer exists.";
    }

    private void DeleteSaved()
    {
        var name = PickedSaved(); if (name == null) return;
        Saved.Delete(name); FillSaved(); _msg.Text = $"Deleted '{name}'.";
    }

    /// <summary>Show or add the steps that make the picked item.</summary>
    private void PlanItem(bool add)
    {
        if (_ctx.CurrentGame is not Game g) return;
        if (_itemPick.Selected < 0 || _itemPick.Selected >= _itemMatches.Count) { _msg.Text = "Search and pick the item you want (the Item row)."; return; }
        _msg.Text = RunPlan(g, _itemMatches[_itemPick.Selected].Id, (int)_planQty.Value, add);
    }

    public string RunPlan(Game g, string itemId, int qty, bool add)
    {
        if (_targets.Count == 0) _targets = Skills.All(g);
        var r = Planner.Plan(g, _targets, itemId, qty);
        var text = r.Lines.Count == 0 ? "No steps needed." : string.Join("\n", r.Lines.Select((l, i) => $"{i + 1}. {l}"));
        if (r.Missing.Count > 0) text += "\nCannot make: " + string.Join("; ", r.Missing);
        if (!add || r.Steps.Count == 0) return text;
        _model.InsertAfter(null, r.Steps); _selected.Clear(); foreach (var e in r.Steps) _selected.Add(e); Rebuild();
        return $"Added {r.Steps.Count} step(s):\n{text}";
    }

    /// <summary>Dev: perform a real mouse drag from row a to row b (1-based) with synthetic events.</summary>
    public string DevDrag(int a, int b)
    {
        var cards = _rows.GetChildren().OfType<Control>().ToList();
        if (a < 1 || b < 1 || a > cards.Count || b > cards.Count) return "no such row";
        if (!_rows.IsVisibleInTree()) return "window not showing";
        _ = DragAsync(cards[a - 1], cards[b - 1]); return "dragging";
    }

    private async System.Threading.Tasks.Task DragAsync(Control from, Control to)
    {
        var tree = (SceneTree)Engine.GetMainLoop(); var vp = _rows.GetViewport();
        Vector2 C(Control c) => c.GlobalPosition + new Vector2(60, c.Size.Y / 2);
        async System.Threading.Tasks.Task Frame() => await _rows.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        async System.Threading.Tasks.Task Move(Vector2 p) { vp.PushInput(new InputEventMouseMotion { Position = p, GlobalPosition = p, ButtonMask = MouseButtonMask.Left }, false); await Frame(); }
        var f = C(from); var t = C(to);
        vp.PushInput(new InputEventMouseMotion { Position = f, GlobalPosition = f }, false); await Frame();
        vp.PushInput(new InputEventMouseButton { Position = f, GlobalPosition = f, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left }, false); await Frame();
        for (int i = 1; i <= 10; i++) await Move(f.Lerp(t, i / 10f));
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
        var added = f.Entries; _model.InsertAfter(anchor, added);
        _selected.Clear(); foreach (var e in added) _selected.Add(e); Rebuild();
        _msg.Text = $"Pasted {added.Count} step(s){(anchor == null ? " at the end" : " after the selection")}.";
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
        FillSaved(name); _codeBox.Text = ""; _msg.Text = $"Imported as '{name}'. Pick it and press Load.";
    }

    private void AddGuard()
    {
        var kind = (GuardKind)_guardKind.Selected; int v = (int)_guardValue.Value;
        if (kind == GuardKind.HpBelow && v > 99) { _msg.Text = "HP percent must be 1-99."; return; }
        (string Id, string Name)? item = null;
        if (kind == GuardKind.ItemBelow)
        {
            if (_itemPick.Selected < 0 || _itemPick.Selected >= _itemMatches.Count) { _msg.Text = "Search and pick the item to watch (the Item row)."; return; }
            item = _itemMatches[_itemPick.Selected];
        }
        _msg.Text = "";
        _model.AddGuard(new Guard { Kind = kind, Value = v, ItemId = item?.Id ?? "", ItemName = item?.Name ?? "" });
    }

    private void AddInterrupt()
    {
        if (_target.Selected < 0 || _target.Selected >= _shownTargets.Count) { _msg.Text = "Pick a skill and target above first."; return; }
        if (_itemPick.Selected < 0 || _itemPick.Selected >= _itemMatches.Count) { _msg.Text = "Search and pick the item to watch (the Item row)."; return; }
        if (_intrRefill.Value <= _intrBelow.Value) { _msg.Text = "The refill amount must be higher than the trigger amount."; return; }
        var t = _shownTargets[_target.Selected]; var item = _itemMatches[_itemPick.Selected];
        _msg.Text = "";
        _model.AddInterrupt(new Interrupt { ItemId = item.Id, ItemName = item.Name, Below = (int)_intrBelow.Value, RefillTo = (int)_intrRefill.Value, Skill = t.Skill, TargetId = t.Id, TargetName = t.Name });
    }

    private void Rebuild()
    {
        if (_dragActive) { _dirty = true; return; }
        _dirty = false; _cardOf.Clear();
        foreach (var c in _rows.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        if (_model.Entries.Count == 0) _rows.AddChild(new Label { Text = "Queue is empty. Use the Add tab to put something in it." });
        foreach (var c in _intrRows.GetChildren()) { _intrRows.RemoveChild(c); c.QueueFree(); }
        if (_model.Interrupts.Count == 0) _intrRows.AddChild(new Label { Text = "  none" });
        foreach (var i in _model.Interrupts.ToList())
        {
            var ir = i; var irow = new HBoxContainer();
            var on = _ctx.GameStyle.Button(new Button { ToggleMode = true, ButtonPressed = ir.Enabled, Text = ir.Enabled ? "On" : "Off", Modulate = ir.Enabled ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.6f, 0.5f), CustomMinimumSize = new Vector2(48, 0) });
            on.Toggled += v => { ir.Enabled = v; _model.Touch(); };
            irow.AddChild(on);
            irow.AddChild(new Label { Text = ir.Describe() + (ir.Note != "" ? $"  [{ir.Note}]" : ""), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(440, 0) });
            var del = _ctx.GameStyle.Button(new Button { Text = "✕" }); del.Pressed += () => _model.RemoveInterrupt(ir);
            irow.AddChild(del); _intrRows.AddChild(Card(irow));
        }
        foreach (var c in _guardRows.GetChildren()) { _guardRows.RemoveChild(c); c.QueueFree(); }
        if (_model.Guards.Count == 0) _guardRows.AddChild(new Label { Text = "  none" });
        foreach (var gd in _model.Guards.ToList())
        {
            var g2 = gd; var grow = new HBoxContainer();
            var on = _ctx.GameStyle.Button(new Button { ToggleMode = true, ButtonPressed = g2.Enabled, Text = g2.Enabled ? "On" : "Off", Modulate = g2.Enabled ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.6f, 0.5f), CustomMinimumSize = new Vector2(48, 0) });
            on.Toggled += v => { g2.Enabled = v; _model.Touch(); };
            grow.AddChild(on);
            grow.AddChild(new Label { Text = "stop if " + g2.Describe(), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(440, 0) });
            var del = _ctx.GameStyle.Button(new Button { Text = "✕" }); del.Pressed += () => _model.RemoveGuard(g2);
            grow.AddChild(del); _guardRows.AddChild(Card(grow));
        }
        _idleLabel.Text = _model.Idle == null ? "Nothing: the character stands still once the queue is done." : $"Then do {_model.Idle.Skill}: {_model.Idle.TargetName} and keep doing it.";
        _selected.RemoveWhere(x => !_model.Entries.Contains(x));
        _selLabel.Text = _selected.Count == 0 ? "Click a step to select (Ctrl/Shift for several)" : $"{_selected.Count} selected";
        int n = 0;
        foreach (var e in _model.Entries.ToList())
        {
            n++;
            var entry = e;
            var product = _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId)?.Product?.DisplayName.ToString();
            var tgt = _targets.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId);
            var when = e.DescribeWhen(product);
            var est = _runner.Estimate(e, tgt);
            var left = est is double ms && e.State is EntryState.Pending or EntryState.Running && ms > 0 ? Pace.Format(ms) : "";
            _rowText[e] = $"{n}. {e.Skill}: {e.TargetName} — {e.Describe(product)}";
            var card = StepCard(entry, n, product, when, left, tgt);
            // drag a step: the rest slide apart to open a gap where it will land (a selected step drags the whole selection)
            _cardOf[entry] = card;
            card.SetDragForwarding(
                Callable.From<Vector2, Variant>(pos => StartDrag(entry, card)),
                Callable.From<Vector2, Variant, bool>((p, d) => { if (!_dragActive || d.VariantType != Variant.Type.Int) return false; PlaceGhost(card, p.Y < card.Size.Y / 2); return true; }),
                Callable.From<Vector2, Variant>((p, d) => CommitDrag()));
            _rows.AddChild(card);
        }
    }
}
