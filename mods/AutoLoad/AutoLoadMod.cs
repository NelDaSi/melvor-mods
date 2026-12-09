using System.Reflection;
using Godot;
using GamesByMalcs.Melvor2.MainMenu;
using GamesByMalcs.Melvor2.Entities.OfflineProgress;
using MelvorMods;

namespace AutoLoad;

/// <summary>
/// Adds an "Auto-load" toggle to every character on the character-select page. The ticked character opens by itself the first
/// time the page shows after the game starts; hold Shift while the page appears to skip it. Only one character can be ticked.
/// It also presses the "Welcome Back" summary's button after a countdown (default 10 s; Shift cancels; data/auto-load/welcome-seconds.txt, 0 = off).
/// </summary>
public sealed class AutoLoadMod : IMod
{
    private const ulong GraceMs = 1500;      // wait after the page shows, so the user can press Shift or untick

    private IModContext _ctx = null!;
    private string _file = "";
    private string _pidFile = "";
    private string _autoId = "";             // Guid of the character that opens by itself; "" = none
    private int _n;
    private bool _done;                      // auto-load already ran (or was skipped) this game session
    private ulong _shownAt;
    private MainMenuView? _view;
    private readonly Dictionary<Guid, Button> _boxes = new();

    // Welcome Back summary
    private int _welcomeSeconds = 10;
    private int _m;
    private OfflineSnapshotModal? _modal;
    private ulong _modalSince;
    private bool _modalCancelled;
    private string _confirmText = "";

    public void Initialize(IModContext context)
    {
        _ctx = context;
        _file = Path.Combine(context.DataDirectory, "auto-load.txt");
        // one id only, even if the file was edited by hand
        try { if (File.Exists(_file)) _autoId = File.ReadAllText(_file).Split('\n')[0].Trim(); }
        catch (Exception ex) { context.Log.Warn("auto-load: could not read auto-load.txt: " + ex.Message); }
        // "already ran" must outlive a mod reload, so it is remembered per game process, not per mod instance
        _pidFile = Path.Combine(context.DataDirectory, "ran-in-process.txt");
        try { if (File.Exists(_pidFile) && File.ReadAllText(_pidFile).Trim() == System.Environment.ProcessId.ToString()) _done = true; }
        catch (Exception ex) { context.Log.Warn("auto-load: could not read ran-in-process.txt: " + ex.Message); }
        try
        {
            var wf = Path.Combine(context.DataDirectory, "welcome-seconds.txt");
            if (File.Exists(wf) && int.TryParse(File.ReadAllText(wf).Trim(), out var ws) && ws >= 0) _welcomeSeconds = ws;
            else File.WriteAllText(wf, _welcomeSeconds.ToString());
        }
        catch (Exception ex) { context.Log.Warn("auto-load: could not read welcome-seconds.txt: " + ex.Message); }
        context.Frame += OnFrame;
        context.Log.Info("Auto Load loaded.");
    }

    public void Shutdown()
    {
        foreach (var b in _boxes.Values) if (GodotObject.IsInstanceValid(b)) { b.GetParent()?.RemoveChild(b); b.QueueFree(); }
        _boxes.Clear();
    }

    /// <summary>Counts down on the "Welcome Back" popup's button and presses it at zero. Holding Shift cancels it for that popup.</summary>
    private void WelcomeTick()
    {
        if (_welcomeSeconds <= 0) return;
        if (_modal == null || !GodotObject.IsInstanceValid(_modal) || !_modal.IsInsideTree())
        {
            _modal = null;
            if (++_m % 5 != 0) return;      // a full tree walk: only twice a second
            _modal = Find<OfflineSnapshotModal>(((SceneTree)Engine.GetMainLoop()).Root);
            if (_modal == null) return;
            _modalSince = Time.GetTicksMsec(); _modalCancelled = false; _confirmText = "";
            _ctx.Log.Info("auto-load: Welcome Back popup found, counting down " + _welcomeSeconds + " s");
        }
        if (Get(_modal, "ConfirmButton") is not BaseButton btn || !GodotObject.IsInstanceValid(btn)) return;
        if (_confirmText == "" && btn is Button b0) _confirmText = b0.Text;
        if (_modalCancelled) return;
        if (Input.IsKeyPressed(Key.Shift)) { _modalCancelled = true; if (btn is Button b1) b1.Text = _confirmText; _ctx.Log.Info("auto-load: Shift held, Welcome Back countdown cancelled"); return; }
        var left = _welcomeSeconds - (int)((Time.GetTicksMsec() - _modalSince) / 1000);
        if (left <= 0)
        {
            _ctx.Log.Info("auto-load: pressing the Welcome Back button");
            _modalCancelled = true;
            if (btn is Button b2) b2.Text = _confirmText;
            btn.EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        if (btn is Button b) b.Text = $"{_confirmText} ({left})";
    }

    private void OnFrame()
    {
        if (++_n % 6 != 0) return;
        try { WelcomeTick(); } catch (Exception ex) { _ctx.Log.Error("auto-load: Welcome Back countdown failed", ex); _welcomeSeconds = 0; }
        if (!_done && _ctx.CurrentGame != null) MarkDone();   // a character is already open (loaded by hand, or the game was not just started)
        if (_view == null || !GodotObject.IsInstanceValid(_view) || !_view.IsInsideTree())
        {
            _view = Find<MainMenuView>(((SceneTree)Engine.GetMainLoop()).Root);
            if (_view == null) { _shownAt = 0; return; }
        }
        if (Get(_view, "SaveSelect") is not SaveSelectPanel panel || !panel.IsVisibleInTree()) { _shownAt = 0; return; }
        if (Get(panel, "ActiveSaveHeaderViews") is not IDictionary<Guid, SaveHeaderView> views || views.Count == 0) return;
        if (_shownAt == 0) _shownAt = Time.GetTicksMsec();

        foreach (var (id, hv) in views) EnsureBox(id, hv);

        if (_done || _autoId == "" || Time.GetTicksMsec() - _shownAt < GraceMs) return;
        MarkDone();
        if (Input.IsKeyPressed(Key.Shift)) { _ctx.Log.Info("auto-load: Shift held, not loading"); return; }
        if (!Guid.TryParse(_autoId, out var want) || !views.TryGetValue(want, out var target))
        { _ctx.Log.Warn("auto-load: the chosen character is no longer in the list"); return; }
        Load(target, want);
    }

    private void EnsureBox(Guid id, SaveHeaderView hv)
    {
        if (!GodotObject.IsInstanceValid(hv)) return;
        var right = (Get(hv, "LoadButton") as Node)?.GetParent();
        if (right == null) return;
        if (_boxes.TryGetValue(id, out var have))
        {
            if (GodotObject.IsInstanceValid(have) && have.GetParent() == right) { Paint(have, _autoId == id.ToString()); return; }
            if (GodotObject.IsInstanceValid(have)) { have.GetParent()?.RemoveChild(have); have.QueueFree(); }
        }
        var box = _ctx.GameStyle.Button(new Button { ToggleMode = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(100, 34) });
        _ctx.GameStyle.Tooltip(box, "Open this character automatically when the game starts (hold Shift to skip)");
        box.AddThemeFontSizeOverride("font_size", 15);
        Paint(box, _autoId == id.ToString());
        box.Toggled += on =>
        {
            _autoId = on ? id.ToString() : "";
            Save();
            Paint(box, on);
            foreach (var o in _boxes.Values) if (GodotObject.IsInstanceValid(o) && o != box) Paint(o, false);
        };
        _ctx.Log.Info("auto-load: card for " + id);
        right.AddChild(box);
        _boxes[id] = box;
    }

    private void MarkDone()
    {
        _done = true;
        try { Directory.CreateDirectory(_ctx.DataDirectory); File.WriteAllText(_pidFile, System.Environment.ProcessId.ToString()); }
        catch (Exception ex) { _ctx.Log.Warn("auto-load: could not write ran-in-process.txt: " + ex.Message); }
    }

    private static void Paint(Button b, bool on)
    {
        b.SetPressedNoSignal(on);
        b.Text = on ? "Auto-load: ON" : "Auto-load: off";
        var col = on ? new Color(0.45f, 0.9f, 0.45f) : new Color(0.75f, 0.75f, 0.75f);
        foreach (var n in new[] { "font_color", "font_pressed_color", "font_hover_color", "font_hover_pressed_color" }) b.AddThemeColorOverride(n, col);
    }

    private void Save()
    {
        try { Directory.CreateDirectory(_ctx.DataDirectory); File.WriteAllText(_file, _autoId); }
        catch (Exception ex) { _ctx.Log.Warn("auto-load: could not save the choice: " + ex.Message); }
    }

    /// <summary>Raises the card's own Selected event, the same thing a finished Load hold does.</summary>
    private void Load(SaveHeaderView hv, Guid id)
    {
        try
        {
            var f = typeof(SaveHeaderView).GetField("Selected", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var d = f?.GetValue(hv) as Delegate;
            if (d == null) { _ctx.Log.Warn("auto-load: no Selected event on the card"); return; }
            var args = new SaveSelectedEventArgs(id, (GamesByMalcs.Melvor2.Saves.ISaveSource)Get(hv, "SaveSource")!);
            _ctx.Log.Info("auto-load: opening " + id);
            d.DynamicInvoke(hv, args);
        }
        catch (Exception ex) { _ctx.Log.Error("auto-load: could not open the character", ex); }
    }

    private static object? Get(object o, string name)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType)
        {
            var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (p != null) return p.GetValue(o);
        }
        return null;
    }

    private static T? Find<T>(Node n) where T : Node
    {
        if (n is T t) return t;
        foreach (var c in n.GetChildren()) { var r = Find<T>(c); if (r != null) return r; }
        return null;
    }
}
