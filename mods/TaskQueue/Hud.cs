using Godot;
using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>
/// The mini bar: the running step, its time left and a pause button while the Task Queue window is closed.
/// By default it is a block in the game's own bottom bar (built like the game's tracker blocks, right after the
/// the right end of the bar, next to the music button); the setting "Where the mini bar goes" can put it in a floating card instead.
/// </summary>
internal sealed class Hud
{
    /// <summary>The footer row: the game's trackers (TrackerView, fills the width) and then its music / event-log buttons.</summary>
    private const string FooterRow = "/root/Main/ApplicationViewContainer/GameView/MainContainer/VBoxContainer/Footer/HBoxContainer";
    private const string FooterTrackers = FooterRow + "/TrackerView/HBoxContainer/MainScrollContainer";
    /// <summary>What the footer shows instead of the trackers while the character does nothing ("Tracker waiting for action...").</summary>
    private const string FooterTrackersIdle = FooterRow + "/TrackerView/HBoxContainer/PendingContainer";
    private const string Tip = "Task Queue: the running step and when it is done. Click to open the Task Queue (F7).";
    /// <summary>The Task Queue's gold, for the block's progress bar.</summary>
    private static readonly Color Stripe = new(0.85f, 0.64f, 0.25f);

    private readonly IModContext _ctx;
    private readonly QueueModel _model;
    private readonly Runner _runner;
    private readonly QueueWindow _window;
    private int _frames;

    // floating card
    private CanvasLayer? _layer;
    private Label _name = null!, _left = null!;
    private ProgressBar _bar = null!;
    private Button _go = null!, _plus = null!;

    // block in the game's bottom bar
    private HBoxContainer? _block;
    private Label _bName = null!, _bLeft = null!;
    private ProgressBar _bBar = null!;
    private TextureButton _bGo = null!;
    private Texture2D? _pauseTex, _playTex;

    public Hud(IModContext ctx, QueueModel model, Runner runner, QueueWindow window)
    {
        _ctx = ctx; _model = model; _runner = runner; _window = window;
        ctx.Settings.Toggle("hud", "Mini bar in the game", "The running step, its time left and a pause button, while the Task Queue window is closed.", true);
        ctx.Settings.Choice("hud_place", "Where the mini bar goes", "Pick where the mini bar is shown.",
            new[] { "In the bottom bar", "Floating card" }, 0,
            new[] { "A block at the right end of the game's bottom bar, next to the music button. Hidden with the other trackers by the eye button.",
                    "A card in the bottom right corner, over the game, with a button to queue what you are doing." });
        ctx.Frame += OnFrame;
    }

    public void Dispose()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) _layer.QueueFree(); _layer = null;
        if (_block != null && GodotObject.IsInstanceValid(_block)) { _block.GetParent()?.RemoveChild(_block); _block.QueueFree(); }
        _block = null;
    }

    private static bool Alive(Node? n) => n != null && GodotObject.IsInstanceValid(n) && n.IsInsideTree();

    // ---- block in the bottom bar (the footer buttons' background, 16 px icon, the trackers' fs12 labels)
    /// <summary>Right-aligned in the footer: between the game's trackers and its music / event-log buttons.</summary>
    private bool AttachBlock()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var row = root.GetNodeOrNull<HBoxContainer>(FooterRow);
        if (row == null || row.GetNodeOrNull("TrackerView") is not Node trackers) return false;
        if (_block == null || !GodotObject.IsInstanceValid(_block)) BuildBlock();
        if (_block!.GetParent() != row) { _block.GetParent()?.RemoveChild(_block); row.AddChild(_block); }
        int want = trackers.GetIndex() + (trackers.GetIndex() < _block.GetIndex() ? 1 : 0);
        if (_block.GetIndex() != want) row.MoveChild(_block, want);
        return true;
    }

    /// <summary>The game's eye button hides its trackers; the block, which sits outside them, follows.</summary>
    /// <remarks>The eye hides both the trackers and the idle placeholder; an idle character (queue paused or waiting) shows only the
    /// placeholder, so the trackers alone are not the test: the block stays while either one is shown.</remarks>
    private static bool TrackersShown()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var trackers = root.GetNodeOrNull<Control>(FooterTrackers);
        var idle = root.GetNodeOrNull<Control>(FooterTrackersIdle);
        if (trackers == null && idle == null) return true;
        return (trackers?.IsVisibleInTree() ?? false) || (idle?.IsVisibleInTree() ?? false);
    }

    private void BuildBlock()
    {
        _pauseTex = ResourceLoader.Load<Texture2D>("res://Assets/Icons/Pause.png");
        _playTex = ResourceLoader.Load<Texture2D>("res://Assets/Icons/Play.png");
        var bold = ResourceLoader.Load<LabelSettings>("res://Assets/Styles/LabelSettings/fs12_bold_shop_quantity.tres");
        var semi = ResourceLoader.Load<LabelSettings>("res://Assets/Styles/LabelSettings/fs12_semibold_shop_quantity.tres");

        _block = new HBoxContainer { Name = "TaskQueueTracker" };
        _block.AddThemeConstantOverride("separation", 10);
        // the same textured background as the game's music / event-log buttons next to it (copied from them, so it
        // stays right if the game changes it), and their hover texture while the mouse is over the block
        var buttons = ((SceneTree)Engine.GetMainLoop()).Root.GetNodeOrNull<Node>(FooterRow + "/HBoxContainer/HBoxContainer");
        var normal = (buttons?.GetNodeOrNull<Control>("MusicButton")?.GetThemeStylebox("panel")?.Duplicate() as StyleBox)
                     ?? new StyleBoxFlat { BgColor = new Color(0.16f, 0.15f, 0.13f) };
        var hover = buttons?.GetNodeOrNull<Control>("EventLog")?.GetThemeStylebox("hover")?.Duplicate() as StyleBox ?? normal;
        normal.ContentMarginLeft = hover.ContentMarginLeft = 12; normal.ContentMarginRight = hover.ContentMarginRight = 12;
        normal.ContentMarginTop = hover.ContentMarginTop = 0; normal.ContentMarginBottom = hover.ContentMarginBottom = 0;   // exactly the buttons' 36 px
        var pc = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand, CustomMinimumSize = new Vector2(0, 36), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        pc.AddThemeStyleboxOverride("panel", normal);
        pc.MouseEntered += () => pc.AddThemeStyleboxOverride("panel", hover);
        pc.MouseExited += () => pc.AddThemeStyleboxOverride("panel", normal);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 10);

        var icon = new TextureRect
        {
            Texture = ResourceLoader.Load<Texture2D>("res://Assets/Icons/CheckeredFlag.png"), CustomMinimumSize = new Vector2(16, 16),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        // label with the time under it in a 4 px bar, like the experience block's level bar
        var mid = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        mid.AddThemeConstantOverride("separation", 4);
        var top = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", 8);
        _bName = new Label { LabelSettings = bold, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bLeft = new Label { LabelSettings = semi, MouseFilter = Control.MouseFilterEnum.Ignore };
        top.AddChild(_bName); top.AddChild(_bLeft);
        _bBar = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 4), MouseFilter = Control.MouseFilterEnum.Ignore };
        _bBar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.45f) });
        _bBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Stripe });
        mid.AddChild(top); mid.AddChild(_bBar);

        var sep = new VSeparator { CustomMinimumSize = new Vector2(0, 16), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bGo = new TextureButton
        {
            TextureNormal = _pauseTex, IgnoreTextureSize = true, StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(16, 16), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        _bGo.Pressed += () => { if (_runner.State == RunnerState.Running) _runner.Pause(); else _runner.Start(); };

        row.AddChild(icon); row.AddChild(mid); row.AddChild(sep); row.AddChild(_bGo);
        pc.AddChild(row); _block.AddChild(pc);
        _block.AddChild(new Control { CustomMinimumSize = new Vector2(12, 0), MouseFilter = Control.MouseFilterEnum.Ignore });   // gap before the music button
        pc.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) _window.Toggle(); };
        _ctx.GameStyle.Tooltip(pc, Tip);
        _ctx.GameStyle.Tooltip(_bGo, "Pause or start the queue");
    }

    // ---- floating card (the old mini bar)
    private void BuildCard()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        _layer = new CanvasLayer { Layer = 90 };
        var holder = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        holder.GrowHorizontal = Control.GrowDirection.Begin; holder.GrowVertical = Control.GrowDirection.Begin;
        holder.AddThemeConstantOverride("margin_right", 16); holder.AddThemeConstantOverride("margin_bottom", 56);   // above the game's bottom bar
        var card = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(330, 0) };
        var sb = new StyleBoxFlat { BgColor = new Color(0.10f, 0.085f, 0.045f, 0.93f), BorderColor = new Color(0.55f, 0.43f, 0.18f), ContentMarginLeft = 10, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6 };
        sb.SetBorderWidthAll(1); sb.SetCornerRadiusAll(6); card.AddThemeStyleboxOverride("panel", sb);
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
        card.AddChild(row); holder.AddChild(card); _layer.AddChild(holder); root.AddChild(_layer);
        card.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) _window.Toggle(); };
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
            bool inBar = _ctx.Settings.GetChoice("hud_place") == 0;
            bool showCard = want && !inBar, showBlock = want && inBar;

            if (!showCard && _layer != null && GodotObject.IsInstanceValid(_layer)) _layer.Visible = false;
            if (!showBlock && _block != null && GodotObject.IsInstanceValid(_block)) _block.Visible = false;
            if (!want) return;

            if (showBlock && !AttachBlock()) return;   // no bottom bar on this screen (character select…)
            if (showCard && (_layer == null || !GodotObject.IsInstanceValid(_layer))) BuildCard();

            // what to show
            var cur = _runner.Current;
            string name, left = ""; double frac = 0; bool hasBar = false;
            if (cur != null)
            {
                name = $"{cur.Skill}: {cur.TargetName}";
                var t = _ctx.CurrentGame is Game g ? _runner.TargetsFor(g).FirstOrDefault(x => x.Skill == cur.Skill && x.Id == cur.TargetId) : null;
                var est = _runner.Estimate(cur, t);
                left = est is double ms && ms > 0 ? $"{Pace.Format(ms)} → {DateTime.Now.AddMilliseconds(ms):HH:mm}" : _runner.Progress;
                frac = _runner.Fraction; hasBar = true;
            }
            else
            {
                int waiting = _model.Entries.Count(e => e.IsOrdered() && e.State == EntryState.Pending);
                name = _runner.State == RunnerState.Paused ? "Task Queue paused" : _runner.Idling ? "Task Queue: " + _runner.Status : waiting > 0 ? $"Task Queue: {waiting} step{(waiting == 1 ? "" : "s")} waiting" : "Task Queue";
            }
            bool running = _runner.State == RunnerState.Running;

            if (showBlock)
            {
                _block!.Visible = TrackersShown();
                // the action block already says the skill, so the block shows the target only
                _bName.Text = cur != null ? cur.TargetName : name;
                _bLeft.Text = left; _bLeft.Visible = left != "";
                _bBar.Value = frac; _bBar.Visible = hasBar;
                _bGo.TextureNormal = running ? _pauseTex : _playTex;
            }
            if (showCard)
            {
                _layer!.Visible = true;
                _name.Text = name; _left.Text = left; _bar.Value = frac; _bar.Visible = hasBar;
                _go.Text = running ? "❚❚" : "▶"; _go.TooltipText = running ? "Pause the queue" : "Start the queue";
                var doing = Doing();
                _plus.Visible = doing != null && !(cur != null && doing.Skill == cur.Skill && doing.Id == cur.TargetId);
                if (doing != null) _plus.TooltipText = $"Add \"{doing.Skill}: {doing.Name}\" to the end of the queue (run for 30 minutes; change it in the window)";
            }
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
