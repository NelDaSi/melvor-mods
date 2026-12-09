using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: builds the panel. The steps fill the left; the right pane is a column of folding
/// sections (add/edit a step, safety rules, when the queue ends, saved queues), one open at a time, so nothing hides behind a tab.</summary>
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

        // ---- header: the one big button, what is running now, then the view switch and the rare actions
        var strip = new HBoxContainer(); strip.AddThemeConstantOverride("separation", 14);
        _startPause = gs.Button(new Button { Text = "Start", CustomMinimumSize = new Vector2(116, 56) });
        var bold17 = GameFont("Bold"); if (bold17 != null) _startPause.AddThemeFontOverride("font", bold17); _startPause.AddThemeFontSizeOverride("font_size", 18);
        _startPause.Pressed += () => { if (_runner.State == RunnerState.Running) _runner.Pause(); else { PrepareRestart(); _runner.Start(); } };
        strip.AddChild(_startPause);
        var nowBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; nowBox.AddThemeConstantOverride("separation", 5);
        var nowTop = new HBoxContainer(); nowTop.AddThemeConstantOverride("separation", 10);
        var nowTag = new Label { Text = "NOW" }; nowTag.AddThemeFontSizeOverride("font_size", 11); nowTag.AddThemeColorOverride("font_color", Muted);
        _nowName = new Label { Text = "Nothing running", TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        if (bold17 != null) _nowName.AddThemeFontOverride("font", bold17); _nowName.AddThemeFontSizeOverride("font_size", 17);
        _nowName.MouseFilter = Control.MouseFilterEnum.Stop; _nowName.MouseDefaultCursorShape = Control.CursorShape.PointingHand; _nowName.TooltipText = "Click to show the running step in the list";
        _nowName.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) ScrollToRunning(); };
        _nowDetail = new Label { HorizontalAlignment = HorizontalAlignment.Right }; _nowDetail.AddThemeColorOverride("font_color", Muted);
        nowTop.AddChild(nowTag); nowTop.AddChild(_nowName); nowTop.AddChild(_nowDetail);
        _nowBar = Bar(10);
        _totalLine = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) }; _totalLine.AddThemeColorOverride("font_color", Muted); _totalLine.AddThemeFontSizeOverride("font_size", 13);
        nowBox.AddChild(nowTop); nowBox.AddChild(_nowBar); nowBox.AddChild(_totalLine);
        strip.AddChild(nowBox);
        _compactBtn = gs.Button(new Button { Text = "Compact", ToggleMode = true, ButtonPressed = _compact, CustomMinimumSize = new Vector2(0, 40), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = "Compact view: every step on one short line, so many more fit without scrolling" });
        _compactBtn.Toggled += on => SetCompact(on);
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
            qpop.AddSeparator("Examples");
            for (int k = 0; k < Examples.Length; k++) qpop.AddItem("Example: " + Examples[k], 200 + k);
        };
        qpop.IdPressed += id =>
        {
            if (id >= 200) { var m = AddExample((int)id - 200); if (m != "") _msg.Text = m; }
            else if (id >= 100) { var names = Saved.Names.ToList(); int k = (int)id - 100; if (k < names.Count) LoadSavedNamed(names[k]); }
            else { OpenSection(SecSaved); if (id == 1) _saveName.GrabFocus(); }
        };
        var rightRow = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; rightRow.AddThemeConstantOverride("separation", 6);
        _safetyChip = gs.Button(new Button { CustomMinimumSize = new Vector2(0, 40), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        _safetyChip.Pressed += () => OpenSection(SecSafety);
        rightRow.AddChild(_safetyChip); rightRow.AddChild(_compactBtn); rightRow.AddChild(_queuesMenu); rightRow.AddChild(more);
        strip.AddChild(rightRow);
        _stripCard = Card(strip); _stripCard.AddThemeStyleboxOverride("panel", StripStyle()); box.AddChild(_stripCard);

        // ---- the steps (left) and the side pane (right)
        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 380) }; split.AddThemeConstantOverride("separation", 12);
        var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.55f }; left.AddThemeConstantOverride("separation", 6);
        var sel = new HBoxContainer(); sel.AddThemeConstantOverride("separation", 4);
        _selLabel = new Label { Text = "Steps", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(70, 0), TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var boldSel = GameFont("Bold"); if (boldSel != null) _selLabel.AddThemeFontOverride("font", boldSel); _selLabel.AddThemeFontSizeOverride("font_size", 15);
        sel.AddChild(_selLabel);
        _selBtns.Clear();
        Button SelBtn(string text, string tip, Action act, bool needsSel = true)
        {
            var b = gs.Button(new Button { Text = text, TooltipText = tip, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }); b.AddThemeFontSizeOverride("font_size", 13);
            b.Pressed += act; sel.AddChild(b); if (needsSel) _selBtns.Add(b); return b;
        }
        SelBtn("All", "Select every step", () => { _selected.Clear(); foreach (var e in _model.Entries) _selected.Add(e); Rebuild(); }, false);
        SelBtn("▲", "Move the selected steps up", () => { _model.MoveMany(_selected, -1); });
        SelBtn("▼", "Move the selected steps down", () => { _model.MoveMany(_selected, 1); });
        SelBtn("Group", "Put the selected steps together in a group you can fold", () => { if (_selected.Count > 0) { var snap = _model.SnapshotFile(); _model.Group(_selected); ShowToast("Grouped. Rename it on its header.", snap); } });
        SelBtn("Duplicate", "Copy the selected steps right after them", () => { var snap = _model.SnapshotFile(); var c = _model.Duplicate(_selected); _selected.Clear(); foreach (var e in c) _selected.Add(e); Rebuild(); if (c.Count > 0) ShowToast($"Duplicated {c.Count} step{(c.Count == 1 ? "" : "s")}.", snap); });
        SelBtn("Copy", "Copy the selected steps to the clipboard (as a share code)", CopySteps);
        SelBtn("Paste", "Insert steps from the clipboard after the selection (or at the end)", PasteSteps, false);
        SelBtn("Remove", "Remove the selected steps", () => RemoveSelected());
        left.AddChild(sel);
        left.AddChild(BuildFilter());
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _rows.AddThemeConstantOverride("separation", 5);
        _scroll = scroll; scroll.AddChild(_rows); left.AddChild(scroll);
        split.AddChild(left);

        var pane = new PanelContainer { CustomMinimumSize = new Vector2(PaneW, 0), SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };   // grows with the window, a bit slower than the list
        var paneStyle = StripStyle(); paneStyle.ContentMarginLeft = 12; paneStyle.ContentMarginRight = 8; paneStyle.ContentMarginTop = 8; paneStyle.ContentMarginBottom = 8;
        pane.AddThemeStyleboxOverride("panel", paneStyle);
        // every section header always shows; only the open section's body scrolls (when the window is small)
        var paneBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill }; paneBox.AddThemeConstantOverride("separation", 6);
        pane.AddChild(paneBox); split.AddChild(pane);
        box.AddChild(split);

        Label Hint(string text = "") { var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; l.AddThemeColorOverride("font_color", Muted); l.AddThemeFontSizeOverride("font_size", 12); return l; }
        Label Cap(string text) { var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; l.AddThemeColorOverride("font_color", Muted); l.AddThemeFontSizeOverride("font_size", 12); return l; }
        // a drop-down that clips long text shows the full choice as its tooltip
        OptionButton Drop(OptionButton o)
        {
            o.ClipText = true; o.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; o.FitToLongestItem = false; o.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; o.CustomMinimumSize = new Vector2(60, 0);
            o.MouseEntered += () => o.TooltipText = o.Selected >= 0 && o.Selected < o.ItemCount ? o.GetItemText(o.Selected) : "";
            return gs.Button(o);
        }
        SpinBox Spin(double min, double val, float w = 88) => new SpinBox { MinValue = min, MaxValue = 100000000, Value = val, Step = 1, CustomMinimumSize = new Vector2(w, 0) };
        // one form line: a short caption in a fixed column, then the fields side by side
        HBoxContainer Line(string cap, params Control[] items)
        {
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 6);
            var c = new Label { Text = cap, CustomMinimumSize = new Vector2(CapW, 0), VerticalAlignment = VerticalAlignment.Center }; c.AddThemeColorOverride("font_color", Muted); c.AddThemeFontSizeOverride("font_size", 12);
            row.AddChild(c); foreach (var i in items) row.AddChild(i); return row;
        }
        // text under a line, lined up with the fields rather than the caption
        Control Under(Control c) { var m = new MarginContainer(); m.AddThemeConstantOverride("margin_left", (int)CapW + 6); m.AddChild(c); return m; }
        Label Unit() { var l = new Label { VerticalAlignment = VerticalAlignment.Center, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(44, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.55f, MouseFilter = Control.MouseFilterEnum.Pass }; return l; }

        // ======== section: add a step / edit the selected step
        var addBody = new VBoxContainer(); addBody.AddThemeConstantOverride("separation", 6);
        _addBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _addBox.AddThemeConstantOverride("separation", 6);
        _skill = Drop(new OptionButton()); foreach (var n in Skills.Names) _skill.AddItem(n);
        _skill.ItemSelected += _ => FillTargets();
        _target = Drop(new OptionButton());
        _target.ItemSelected += _ => { _pendingGoals.Clear(); ShowPending(); FillRules(); if (_loadoutPick != null) FillLoadouts(); RefreshForm(); };
        _whatBox = Line("Do", _skill, _target);
        _addBox.AddChild(BuildRecent());
        _addBox.AddChild(_whatBox);

        _itemSearch = new LineEdit { PlaceholderText = "search item…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        _itemSearch.TextChanged += t => { FillItems(t); RefreshForm(); };
        _itemPick = Drop(new OptionButton()); _itemPick.ItemSelected += _ => RefreshForm();
        _itemBox = Line("Item", _itemSearch, _itemPick);
        _addBox.AddChild(_itemBox);

        _loadoutPick = Drop(new OptionButton());
        _loadoutBox = Line("Loadout", _loadoutPick);
        _addBox.AddChild(_loadoutBox);
        FillLoadouts();

        _stepForm = new VBoxContainer(); _stepForm.AddThemeConstantOverride("separation", 6);
        _rule = Drop(new OptionButton()); _rule.ItemSelected += _ => RefreshForm();
        _value = Spin(0, 100); _value.ValueChanged += _ => RefreshForm();
        _value.GetLineEdit().TextSubmitted += _ => { _value.Apply(); AddEntry(); };   // Enter in the amount adds the step
        _valueUnit = Unit();
        _stepForm.AddChild(Line("Until", _rule, _value, _valueUnit));
        _ruleHint = Hint(); _stepForm.AddChild(Under(_ruleHint));

        _when = Drop(new OptionButton()); foreach (var w in Whens) _when.AddItem(w.Label);
        _when.ItemSelected += _ => RefreshForm();
        _whenValue = Spin(1, 100); _whenValue.ValueChanged += _ => RefreshForm();
        _whenValue.GetLineEdit().TextSubmitted += _ => { _whenValue.Apply(); AddEntry(); };
        _whenUnit = Unit();
        _stepForm.AddChild(Line("Only if", _when, _whenValue, _whenUnit));
        _whenHint = Hint(); _stepForm.AddChild(Under(_whenHint));

        // more options: a second way for the step to end
        var orBtn = gs.Button(new Button { Text = "Save this goal, add another", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); orBtn.Pressed += AddOrGoal;
        var orClr = gs.Button(new Button { Text = "Clear goals" }); orClr.Pressed += () => { _pendingGoals.Clear(); ShowPending(); RefreshForm(); };
        _moreBox = new VBoxContainer(); _moreBox.AddThemeConstantOverride("separation", 4); _moreBox.Visible = false;
        _moreBox.AddChild(Hint("The step ends at whichever goal is reached first. Set a goal under Until, press the first button, set the next goal, then press Add."));
        var orRow = new HBoxContainer(); orRow.AddThemeConstantOverride("separation", 6); orRow.AddChild(orBtn); orRow.AddChild(orClr); _moreBox.AddChild(orRow);
        _pendingLbl = new Label { Modulate = new Color(0.8f, 0.9f, 1f), AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false, CustomMinimumSize = new Vector2(60, 0) };
        _moreBox.AddChild(_pendingLbl);
        _moreBtn = gs.Button(new Button { Text = "More goals ▸", Flat = true, Alignment = HorizontalAlignment.Left, TooltipText = "Give the step a second way to end (whichever comes first)" });
        _moreBtn.AddThemeFontSizeOverride("font_size", 13);
        _moreBtn.Pressed += () => { _moreBox.Visible = !_moreBox.Visible; _moreBtn.Text = _moreBox.Visible ? "More goals ▾" : "More goals ▸"; };

        _ingr = gs.Button(new Button { ToggleMode = true, ButtonPressed = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 30), TooltipText = "Also add the steps that make what this needs (bars, ores, raw fish…)" });
        _ingr.AddThemeFontSizeOverride("font_size", 13);
        void ShowIngr() { _ingr.Text = _ingr.ButtonPressed ? "Make ingredients first: yes" : "Make ingredients first: no"; _ingr.Modulate = _ingr.ButtonPressed ? new Color(0.6f, 1f, 0.6f) : Colors.White; }
        ShowIngr();
        _ingr.Toggled += _ => { ShowIngr(); RefreshForm(); };
        _ingrBox = new PanelContainer(); _ingrBox.AddThemeStyleboxOverride("panel", new StyleBoxEmpty()); _ingrBox.AddChild(_ingr);
        var optRow = new HBoxContainer(); optRow.AddThemeConstantOverride("separation", 6); optRow.AddChild(_moreBtn); optRow.AddChild(_ingrBox);
        _ingrBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _stepForm.AddChild(optRow); _stepForm.AddChild(_moreBox);

        _previewBox = new PanelContainer(); _previewBox.AddThemeStyleboxOverride("panel", Round(new Color(0.09f, 0.08f, 0.06f), new Color(0.36f, 0.32f, 0.25f), 6, 7));
        var pv = new VBoxContainer(); pv.AddThemeConstantOverride("separation", 3);
        pv.AddChild(Cap("WHAT WILL HAPPEN"));
        _previewLbl = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0) }; _previewLbl.AddThemeFontSizeOverride("font_size", 13);
        pv.AddChild(_previewLbl); _previewBox.AddChild(pv);
        _stepForm.AddChild(_previewBox);
        _addStepBtn = gs.Button(new Button { Text = "Add step", CustomMinimumSize = new Vector2(0, 38) });
        var boldAdd = GameFont("Bold"); if (boldAdd != null) _addStepBtn.AddThemeFontOverride("font", boldAdd);
        _addStepBtn.Modulate = new Color(0.7f, 1f, 0.7f); _addStepBtn.Pressed += AddEntry;
        _stepForm.AddChild(_addStepBtn);
        _addBox.AddChild(_stepForm);
        addBody.AddChild(_addBox);

        // edit mode: one step selected
        _editBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false }; _editBox.AddThemeConstantOverride("separation", 8);
        var editHead = new HBoxContainer(); editHead.AddThemeConstantOverride("separation", 6);
        _editName = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        var boldEdit = GameFont("Bold"); if (boldEdit != null) _editName.AddThemeFontOverride("font", boldEdit); _editName.AddThemeFontSizeOverride("font_size", 16);
        var newStep = gs.Button(new Button { Text = "+ New step", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Back to the form for adding a step (Esc)" }); newStep.Pressed += () => { _addGroup = null; _selected.Clear(); Rebuild(); };
        editHead.AddChild(_editName); editHead.AddChild(newStep);
        _editBox.AddChild(editHead);
        _editGoal = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0), Visible = false }; _editBox.AddChild(_editGoal);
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
        addBody.AddChild(_editBox);

        // ======== section: safety rules
        var guardBody = new VBoxContainer(); guardBody.AddThemeConstantOverride("separation", 6);
        guardBody.AddChild(Hint("While the queue runs: when one of these happens, it pauses (or skips the running step) and stops your character."));
        _guardRows = new VBoxContainer(); _guardRows.AddThemeConstantOverride("separation", 4); guardBody.AddChild(_guardRows);
        _guardForm = new VBoxContainer(); _guardForm.AddThemeConstantOverride("separation", 6);
        _guardKind = Drop(new OptionButton()); _guardKind.AddItem("my HP (fights)"); _guardKind.AddItem("my combat food (fights)"); _guardKind.AddItem("an item I own");
        _guardKind.AddItem("free bank slots"); _guardKind.AddItem("ammo or spell casts (fights)"); _guardKind.AddItem("prayer points (fights)"); _guardKind.AddItem("my gold");
        _guardKind.ItemSelected += _ => RefreshGuardForm();
        _guardValue = Spin(1, 30); _guardValue.ValueChanged += _ => RefreshGuardForm();
        _guardUnit = Unit();
        _gItemSearch = new LineEdit { PlaceholderText = "search item…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        _gItemPick = Drop(new OptionButton()); _gItemPick.ItemSelected += _ => RefreshGuardForm();
        _gItemSearch.TextChanged += t =>
        {
            _gItemPick.Clear(); _gItemMatches.Clear();
            if (_ctx.CurrentGame is Game gg && t.Trim().Length >= 2) { _gItemMatches = Skills.AllItems(gg).Where(i => i.Name.Contains(t.Trim(), StringComparison.OrdinalIgnoreCase)).Take(40).ToList(); foreach (var m in _gItemMatches) _gItemPick.AddItem(m.Name); }
            RefreshGuardForm();
        };
        _guardAct = Drop(new OptionButton()); _guardAct.AddItem("pause the queue"); _guardAct.AddItem("skip the step, carry on");
        _guardJunk = new CheckBox { Text = "sell the junk list first", TooltipText = "Before it pauses or skips: sell everything on the junk list (below). Only when that does not free enough slots does it stop anything." };
        _guardForm.AddChild(Line("When", _guardKind));
        _guardItemBox = Line("Item", _gItemSearch, _gItemPick); _guardForm.AddChild(_guardItemBox);
        _guardForm.AddChild(Line("drops below", _guardValue, _guardUnit));
        _guardForm.AddChild(Line("then", _guardAct));
        _guardForm.AddChild(Line("", _guardJunk));
        var addG = gs.Button(new Button { Text = "+ Add safety rule", CustomMinimumSize = new Vector2(0, 34) }); addG.Pressed += AddGuard; _guardForm.AddChild(addG);
        RefreshGuardForm();
        guardBody.AddChild(_guardForm);
        guardBody.AddChild(new HSeparator());
        guardBody.AddChild(BuildJunk());

        // ======== section: when the queue ends
        var idleBody = new VBoxContainer(); idleBody.AddThemeConstantOverride("separation", 6);
        _idleLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(60, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var idleClear = gs.Button(new Button { Text = "Do nothing", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Stand still once the queue has finished" }); idleClear.Pressed += () => { _model.Idle = null; _model.Touch(); };
        var idleRow = new HBoxContainer(); idleRow.AddThemeConstantOverride("separation", 8); idleRow.AddChild(_idleLabel); idleRow.AddChild(idleClear);
        idleBody.AddChild(Card(idleRow));
        _idleSkill = Drop(new OptionButton()); foreach (var n in Skills.Names.Where(n => n is not ("Sell" or "Equip" or "Wait"))) _idleSkill.AddItem(n);
        _idleSkill.ItemSelected += _ => FillIdleTargets();
        _idleTarget = Drop(new OptionButton());
        idleBody.AddChild(Line("Then do", _idleSkill, _idleTarget));
        var idleSet = gs.Button(new Button { Text = "Do this when the queue finishes", CustomMinimumSize = new Vector2(0, 34) }); idleSet.Pressed += SetIdle;
        idleBody.AddChild(idleSet);
        idleBody.AddChild(Hint("Not used while the queue is empty, paused or keeping something stocked."));

        // ======== section: saved queues and share codes
        var savedBody = new VBoxContainer(); savedBody.AddThemeConstantOverride("separation", 6);
        _savedRows = new VBoxContainer(); _savedRows.AddThemeConstantOverride("separation", 4); savedBody.AddChild(_savedRows);
        _saveName = new LineEdit { PlaceholderText = "name, e.g. Ore stock", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        var saveB = gs.Button(new Button { Text = "Save", TooltipText = "Save the current queue under this name (same name overwrites)" }); saveB.Pressed += SaveCurrent;
        savedBody.AddChild(Line("Save as", _saveName, saveB));
        _codeBox = new LineEdit { PlaceholderText = "paste a TQ1: code", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0) };
        var impB = gs.Button(new Button { Text = "Import", TooltipText = "Add the pasted code (or the clipboard) to your saved queues, named by the box above" }); impB.Pressed += ImportCode;
        savedBody.AddChild(Line("Share code", _codeBox, impB));
        var copyB = gs.Button(new Button { Text = "Copy a share code for my queue", CustomMinimumSize = new Vector2(0, 32) }); copyB.Pressed += CopyCode;
        savedBody.AddChild(copyB);
        savedBody.AddChild(Hint("Loading a saved queue replaces the one you have now; Undo brings it back."));
        FillSaved();

        _secs.Clear();
        foreach (var (title, body) in new (string, Control)[] { ("Add a step", addBody), ("Safety rules", guardBody), ("When the queue ends", idleBody), ("Saved queues & sharing", savedBody), ("History", BuildHistory()) })
            paneBox.AddChild(SectionFold(title, body));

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
        // the toast and the resize grip share the bottom line
        var bottom = new HBoxContainer(); bottom.AddThemeConstantOverride("separation", 8);
        _toast.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var gripBox = new VBoxContainer(); gripBox.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill }); gripBox.AddChild(ResizeHandle(holder));
        bottom.AddChild(_toast); bottom.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); bottom.AddChild(gripBox);
        _toast.VisibilityChanged += () => bottom.GetChild<Control>(1).Visible = !_toast.Visible;
        box.AddChild(bottom);
        ApplySize(holder, _size);
        _formReady = true; RefreshForm();
        OpenSection(_startSec is >= 0 and <= SecHistory ? _startSec : SecAdd);
        ApplyCompactChrome();
        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
    }

    /// <summary>A folding section of the side pane: a header bar (title on the left, a short summary on the right) over its body.</summary>
    private Control SectionFold(string title, Control body)
    {
        var gs = _ctx.GameStyle;
        var wrap = new VBoxContainer(); wrap.AddThemeConstantOverride("separation", 6);
        var head = gs.Button(new Button { Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true });
        var bold = GameFont("Bold"); if (bold != null) head.AddThemeFontOverride("font", bold); head.AddThemeFontSizeOverride("font_size", 14);
        var sum = new Label { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        sum.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); sum.OffsetRight = -12; sum.OffsetLeft = 170;
        sum.AddThemeColorOverride("font_color", Muted); sum.AddThemeFontSizeOverride("font_size", 12);
        head.AddChild(sum);
        int idx = _secs.Count;
        head.Pressed += () => OpenSection(idx);
        var inner = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; inner.AddThemeConstantOverride("margin_left", 2); inner.AddThemeConstantOverride("margin_right", 8); inner.AddThemeConstantOverride("margin_bottom", 4); inner.AddChild(body);
        var sc = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        sc.AddChild(inner);
        wrap.AddChild(head); wrap.AddChild(sc);
        _secs.Add((head, sum, sc, title));
        return wrap;
    }

    /// <summary>Used by the dev driver: type into the item search box.</summary>
    public void Search(string text) { Ensure(); _itemSearch.Text = text; FillItems(text); }
}
