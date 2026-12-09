using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: builds the panel and its three tabs.</summary>
internal sealed partial class QueueWindow
{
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
}
