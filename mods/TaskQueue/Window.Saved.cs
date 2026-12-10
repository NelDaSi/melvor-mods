using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>The Task Queue window: saved queues, share codes, copy and paste.</summary>
internal sealed partial class QueueWindow
{
    private void FillSaved(string? select = null)
    {
        foreach (var c in _savedRows.GetChildren()) { _savedRows.RemoveChild(c); c.QueueFree(); }
        var names = Saved.Names.ToList();
        if (names.Count == 0) _savedRows.AddChild(new Label { Text = "Nothing saved yet. Type a name below and press Save." });
        var bold = GameFont("Bold");
        foreach (var n in names)
        {
            var name = n; var q = Saved.Items[name];
            int steps = q.Entries.Count, kept = q.Entries.Count(e => e.IsKeep());
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; info.AddThemeConstantOverride("separation", 2);
            var nl = new Label { Text = name, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, TooltipText = name, MouseFilter = Control.MouseFilterEnum.Pass }; if (bold != null) nl.AddThemeFontOverride("font", bold); nl.AddThemeFontSizeOverride("font_size", 15);
            var dl = new Label { Text = $"{steps} step{(steps == 1 ? "" : "s")}" + (kept > 0 ? $"  ·  {kept} kept stocked" : "") }; dl.AddThemeColorOverride("font_color", Muted); dl.AddThemeFontSizeOverride("font_size", 12);
            info.AddChild(nl); info.AddChild(dl);
            var load = _ctx.GameStyle.Button(new Button { Text = "Load", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Replace the queue with this one" }); load.Pressed += () => LoadSavedNamed(name);
            var del = _ctx.GameStyle.Button(new Button { Text = "✕", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, TooltipText = "Delete this saved queue" }); del.Pressed += () => { Saved.Delete(name); FillSaved(); _msg.Text = $"Deleted '{name}'."; };
            row.AddChild(info); row.AddChild(load); row.AddChild(del); _savedRows.AddChild(Card(row));
        }
        RefreshSummaries();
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
}
