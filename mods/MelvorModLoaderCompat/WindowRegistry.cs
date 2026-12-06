using Godot;

namespace MelvorModLoader;

/// <summary>Registered mod windows + global hotkey polling (edge-detected, skipped while typing in a text field).</summary>
internal sealed class WindowRegistry
{
    private readonly List<ModWindow> _windows = new();
    private readonly Dictionary<ModWindow, bool> _down = new();
    private readonly Action<string> _log;
    public WindowRegistry(Action<string> log) { _log = log; }
    public IReadOnlyList<ModWindow> Windows => _windows;

    public ModWindow Add(string mod, string title, Action toggle, Key defaultKey)
    {
        var id = $"{mod}/{title}";
        var w = new ModWindow(id, mod, title, new KeyChord(defaultKey), toggle);
        _windows.Add(w); _down[w] = false;
        _log($"[compat] window '{id}' registered, key {w.KeyLabel}");
        return w;
    }

    public void Poll()
    {
        if (_windows.Count == 0) return;
        var typing = ((SceneTree)Engine.GetMainLoop()).Root.GuiGetFocusOwner() is LineEdit or TextEdit;
        foreach (var w in _windows)
        {
            var k = w.Key;
            bool now = !k.IsNone && !typing && Input.IsKeyPressed(k.Key)
                && Input.IsKeyPressed(Key.Ctrl) == k.Ctrl && Input.IsKeyPressed(Key.Shift) == k.Shift && Input.IsKeyPressed(Key.Alt) == k.Alt;
            if (now && !_down[w])
            {
                try { w.Press(); } catch (Exception ex) { _log($"[compat] window '{w.Id}' toggle threw: {ex}"); }
            }
            _down[w] = now;
        }
    }
}
