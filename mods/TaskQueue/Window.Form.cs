using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: the add-a-step form, step building and planning, safety-rule form.</summary>
internal sealed partial class QueueWindow
{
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
        // an item name does not fit next to the amount: the hint line under it already names it
        _valueUnit.Visible = _valueUnit.Text is { Length: > 0 and <= 10 }; _whenUnit.Visible = _whenUnit.Text is { Length: > 0 and <= 10 };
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
            RuleType.XpGain => ("XP", $"Stops after it has gained {n} {skill} XP."),
            RuleType.GoldAtLeast => ("gold", $"Stops once you have {n} gold."),
            RuleType.Clock => ("", $"Stops at {nv / 100 % 24:00}:{nv % 100 % 60:00} (type the time as 4 digits: 2330 = 23:30; tomorrow if that time has passed)."),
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

    /// <summary>The safety-rule form (Safety rules section): the item picker only for item rules, and the unit next to the number.</summary>
    private void RefreshGuardForm()
    {
        if (_guardKind == null) return;
        _guardItemBox.Visible = _guardKind.Selected == 2;
        if (_guardJunk != null) _guardJunk.GetParent<Control>().Visible = _guardKind.Selected == 3;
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
        if (steps.Count == 1) _model.Remember(steps[0]);
        _model.InsertAfter(into is { Count: > 0 } ? into[^1] : null, steps); _pendingGoals.Clear(); ShowPending(); _addGroup = null;
        ShowToast($"Added {steps.Count} step{(steps.Count == 1 ? "" : "s")}." + (note != "" ? "  " + note : ""), snapAdd);
        if (t.IsCombat && !_model.Guards.Any(x => x.Enabled && x.Kind == GuardKind.HpBelow))
        {   // fights get a safety net by default; remove it in the Safety rules section if you don't want it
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
            if (_openSec != SecAdd) OpenSection(SecAdd);   // clicking a step shows its editor, whatever section was open
        }
        _editValueRow.Visible = one.Rule != RuleType.Forever;
        _editName.Text = $"{one.Skill}: {one.TargetName}";
        _editGoal.Visible = false;   // the fields below say it all
        var h = HintText(one.Rule, one.When, product ?? "items", one.ItemName != "" ? one.ItemName : "the picked item", one.Skill, (int)_editValue.Value, (int)_editWhenVal.Value);
        _editRuleCap.Text = Rules.FirstOrDefault(r => r.Rule == one.Rule).Label ?? "How much?";
        (_editUnit.Text, _editHint.Text, _editWhenUnit.Text, _editWhenHint.Text) = h;
        _editUnit.Visible = _editUnit.Text != ""; _editHint.Visible = _editHint.Text != "";
        _editWhenRow.Visible = one.When != WhenType.Always;
        _editWhenCap.Text = "Only if: " + Whens.First(x => x.When == one.When).Label; _editWhenUnit.Visible = _editWhenUnit.Text != ""; _editWhenHint.Visible = _editWhenHint.Text != "";
        var est = _runner.Estimate(one, tgt);
        var state = one.State switch { EntryState.Running => "Running", EntryState.Done => "Done", EntryState.Failed => "Failed", EntryState.Skipped => "Skipped", _ => "Waiting" };
        _editInfo.Text = state + (one.State == EntryState.Running && _runner.Progress != "" ? "  ·  " + _runner.Progress : one.State == EntryState.Done && one.Note != "" ? "  ·  " + one.Note : "") + (est is double ms && ms > 0 && one.State is EntryState.Pending or EntryState.Running ? $"\nTime left: about {Pace.Format(ms)}" : "") + (one.State is EntryState.Failed && one.Note != "" ? "\n" + one.Note : "");
        _editRun.Text = one.State is EntryState.Failed or EntryState.Skipped ? "Retry from here" : "Run this now";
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
        _model.AddGuard(new Guard { Kind = kind, Value = v, SkipStep = _guardAct.Selected == 1, SellJunk = kind == GuardKind.BagSlotsBelow && _guardJunk.ButtonPressed, ItemId = item?.Id ?? "", ItemName = item?.Name ?? "" });
    }
}
