using Godot;
using MelvorMods;

namespace GameSpeed;

/// <summary>
/// Runs the whole game faster by changing Godot's time scale: 1x, 4x or 16x. The speed is picked in the small window (F9) or in the
/// Mods window. It goes back to 1x when the mod unloads, and (unless "Keep speed" is on) every time the game starts.
/// </summary>
public sealed class GameSpeedMod : IMod
{
    private static readonly double[] Factors = { 1, 4, 16 };
    private static readonly string[] Labels = { "1x  (normal)", "4x", "16x" };

    private IModContext _ctx = null!;
    private Control? _panel;
    private readonly List<Button> _buttons = new();
    private Label _note = null!;
    private int _baseTps = 60, _baseSteps = 8;   // the engine's own values, put back at 1x and on unload
    private int _applied;     // index of the speed we last set; the setting may change behind our back (Mods window)
    private int _n;

    private int Picked => Math.Clamp(_ctx.Settings.GetChoice("speed"), 0, Factors.Length - 1);

    public void Initialize(IModContext context)
    {
        _ctx = context;
        // reload-safe: if we are reloaded while sped up the engine already holds our values, so only trust a 60/8 style baseline
        _baseTps = Engine.PhysicsTicksPerSecond > 60 ? 60 : Engine.PhysicsTicksPerSecond; _baseSteps = Engine.MaxPhysicsStepsPerFrame > 8 ? 8 : Engine.MaxPhysicsStepsPerFrame;
        context.Settings.Choice("speed", "Game speed", "How fast the game runs. Everything speeds up together: actions, timers, combat, growing crops.",
            Labels, 0, new[] { "Normal speed.", "Four times as fast.", "Sixteen times as fast. Combat comes at you sixteen times as fast too, so watch your health and food." });
        context.Settings.Toggle("keep", "Keep speed after a restart", "Start the game at the speed you left it on. Off means the game always starts at normal speed.", false);
        if (!context.Settings.GetBool("keep")) context.Settings.SetNumber("speed", 0);
        context.AddWindow("Game Speed", Toggle, Key.F9, topBarButton: true);
        context.Frame += OnFrame;
        Apply(Picked);
        context.Log.Info($"Game Speed loaded ({Factors[_applied]}x).");
    }

    public void Shutdown()
    {
        Engine.PhysicsTicksPerSecond = _baseTps; Engine.MaxPhysicsStepsPerFrame = _baseSteps;
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) { _ctx.GameStyle.CloseModal(_panel); _panel.QueueFree(); }
        _panel = null;
    }

    /// <summary>The game counts physics ticks and ignores Godot's time scale, so speeding up means running more physics ticks per second (and allowing that many per frame).</summary>
    private void Apply(int i)
    {
        _applied = i; int k = (int)Factors[i];
        Engine.MaxPhysicsStepsPerFrame = Math.Max(_baseSteps, 2 * k + 2);
        Engine.PhysicsTicksPerSecond = _baseTps * k;
    }

    private void OnFrame()
    {
        if (Picked != _applied) { Apply(Picked); _ctx.Log.Info($"Game speed {Factors[_applied]}x"); Refresh(); }
        if (++_n % 30 == 0) Refresh();
        if (_n % 15 == 0) DevTrigger();
    }

    /// <summary>Dev/test: write 1, 4 or 16 into ~/melvor-mods-runtime/control/gamespeed.txt to press that button.</summary>
    private void DevTrigger()
    {
        try
        {
            var f = Path.GetFullPath(Path.Combine(_ctx.DataDirectory, "..", "..", "control", "gamespeed.txt"));
            if (!File.Exists(f)) return;
            var txt = File.ReadAllText(f).Trim(); File.Delete(f);
            int i = Array.FindIndex(Factors, x => x.ToString() == txt);
            if (i >= 0) { _ctx.Settings.SetNumber("speed", i); Apply(i); Refresh(); _ctx.Log.Info($"Game speed {Factors[i]}x (dev trigger)"); }
        }
        catch (Exception ex) { _ctx.Log.Warn("game-speed: " + ex.Message); }
    }

    private bool Visible => _panel != null && GodotObject.IsInstanceValid(_panel) && _ctx.GameStyle.IsModalOpen(_panel);

    private void Toggle()
    {
        Ensure();
        if (Visible) _ctx.GameStyle.CloseModal(_panel!);
        else { Refresh(); _ctx.GameStyle.OpenModal(_panel!); }
    }

    private void Refresh()
    {
        if (!Visible) return;
        for (int i = 0; i < _buttons.Count; i++) _buttons[i].ButtonPressed = i == _applied;
        _note.Text = _applied == 0 ? "The game is running at normal speed."
            : $"The game is running {Factors[_applied]} times as fast. Enemies hit {Factors[_applied]} times as often too, so keep an eye on your health and food.";
    }

    private void Ensure()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) return;
        var gs = _ctx.GameStyle;
        var holder = new VBoxContainer { CustomMinimumSize = new Vector2(440, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        holder.AddThemeConstantOverride("separation", -18);
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(gs.Ribbon("Game Speed")); holder.AddChild(ribbonRow);
        var back = new PanelContainer(); back.AddThemeStyleboxOverride("panel", gs.Backing());
        var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", gs.Panel());
        var margin = new MarginContainer(); foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18); margin.AddThemeConstantOverride("margin_top", 26);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 12);

        var head = new HBoxContainer(); var close = gs.CloseButton(); close.Pressed += Toggle;
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); head.AddChild(close); box.AddChild(head);

        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
        for (int i = 0; i < Factors.Length; i++)
        {
            int k = i;
            var b = gs.Button(new Button { Text = $"{Factors[i]}x", ToggleMode = true, CustomMinimumSize = new Vector2(120, 48), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            b.AddThemeFontSizeOverride("font_size", 20);
            b.Pressed += () => { _ctx.Settings.SetNumber("speed", k); Apply(k); Refresh(); };
            _buttons.Add(b); row.AddChild(b);
        }
        box.AddChild(row);
        _note = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(380, 0) };
        _note.AddThemeFontSizeOverride("font_size", 13); _note.AddThemeColorOverride("font_color", new Color(0.66f, 0.64f, 0.58f));
        box.AddChild(_note);

        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        _panel = holder;
    }
}
