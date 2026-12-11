using System.Text.Json;
using Godot;

namespace MelvorMods.Host;

public readonly record struct KeyChord(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    public bool IsNone => Key == Key.None;
    public override string ToString() =>
        IsNone ? "Off" : (Ctrl ? "Ctrl+" : "") + (Shift ? "Shift+" : "") + (Alt ? "Alt+" : "") + OS.GetKeycodeString(Key);
    public static KeyChord Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text == "Off") return default;
        bool c = false, s = false, a = false; var k = Key.None;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
            switch (part.ToLowerInvariant())
            {
                case "ctrl": c = true; break;
                case "shift": s = true; break;
                case "alt": a = true; break;
                default: k = OS.FindKeycodeFromString(part); break;
            }
        return new KeyChord(k, c, s, a);
    }
}

internal sealed class ModWindow : IModWindow
{
    private readonly Action _toggle;
    public ModWindow(string id, string title, KeyChord def, Action toggle) { Id = id; Title = title; Default = def; Chord = def; _toggle = toggle; }
    public string Id { get; }
    public string Title { get; }
    public KeyChord Default { get; }
    public KeyChord Chord { get; set; }
    public bool TopBar { get; init; }
    /// <summary>Has its own button in the top bar (when TopBar). Unpinned top-bar windows open from the Mods window (Esc menu).</summary>
    public bool Pinned { get; set; }
    public string KeyLabel => Chord.ToString();
    public event Action? Changed;
    public void Toggle() => _toggle();
    public void RaiseChanged() => Changed?.Invoke();
}

/// <summary>Mod windows, their hotkeys (persisted in hotkeys.json) and the per-frame hotkey poll.</summary>
internal sealed class WindowRegistry
{
    private readonly List<ModWindow> _windows = new();
    private readonly Dictionary<ModWindow, bool> _down = new();
    private readonly Dictionary<string, string> _saved = new();
    private readonly string _file;
    private readonly FileLog _log;
    private ModWindow? _capturing;

    public WindowRegistry(string home, FileLog log)
    {
        _log = log; _file = Path.Combine(home, "hotkeys.json");
        try { if (File.Exists(_file)) foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_file)) ?? new()) _saved[kv.Key] = kv.Value; }
        catch (Exception ex) { log.Error("hotkeys.json unreadable, ignoring", ex); }
    }

    public IReadOnlyList<ModWindow> Windows => _windows;
    public ModWindow? Capturing => _capturing;
    public event Action? Changed;

    public ModWindow Add(string modId, string title, Action toggle, Key defaultKey, bool topBar = false, bool pinDefault = false)
    {
        var id = $"{modId}/{title}";
        var w = new ModWindow(id, title, new KeyChord(defaultKey), toggle) { TopBar = topBar, Pinned = pinDefault };
        if (_saved.TryGetValue(id, out var s)) w.Chord = KeyChord.Parse(s);
        if (_saved.TryGetValue(PinKey(id), out var pin)) w.Pinned = pin == "1";
        _windows.Add(w); _down[w] = false;
        _log.Info($"window '{id}' registered, key {w.KeyLabel}");
        Changed?.Invoke();
        return w;
    }

    public void RemoveMod(string modId)
    {
        foreach (var w in _windows.Where(w => w.Id.StartsWith(modId + "/")).ToList()) { _windows.Remove(w); _down.Remove(w); }
        if (_capturing != null && !_windows.Contains(_capturing)) _capturing = null;
        Changed?.Invoke();
    }

    public bool TryGet(string id, out ModWindow w) { w = _windows.FirstOrDefault(x => x.Id == id)!; return w != null; }

    private static string PinKey(string windowId) => "pin:" + windowId;   // kept in hotkeys.json next to the keys

    public void SetPinned(ModWindow w, bool pinned) { w.Pinned = pinned; _saved[PinKey(w.Id)] = pinned ? "1" : "0"; Save(); Changed?.Invoke(); }

    public void SetKey(ModWindow w, KeyChord k) { w.Chord = k; _saved[w.Id] = k.ToString(); Save(); w.RaiseChanged(); Changed?.Invoke(); }
    public void ResetAll()
    {
        foreach (var w in _windows) { w.Chord = w.Default; w.RaiseChanged(); }
        foreach (var k in _saved.Keys.Where(k => !k.StartsWith("pin:")).ToList()) _saved.Remove(k);   // keys only: pins stay
        Save(); Changed?.Invoke();
    }
    public IEnumerable<ModWindow> Sharing(ModWindow w) =>
        w.Chord.IsNone ? Enumerable.Empty<ModWindow>() : _windows.Where(o => o != w && o.Chord == w.Chord);

    private void Save()
    {
        try { File.WriteAllText(_file, JsonSerializer.Serialize(_saved, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { _log.Error("could not save hotkeys.json", ex); }
    }

    public void BeginCapture(ModWindow w) { _capturing = w; Changed?.Invoke(); }
    public void CancelCapture() { _capturing = null; Changed?.Invoke(); }

    private static readonly Key[] Modifiers = { Key.Ctrl, Key.Shift, Key.Alt, Key.Meta };
    private static readonly Key[] AllKeys = Enum.GetValues<Key>().Where(k => k != Key.None && !Modifiers.Contains(k)).ToArray();

    /// <summary>Called every frame on the main thread.</summary>
    public void Poll()
    {
        if (_capturing != null) { PollCapture(); return; }
        if (_windows.Count == 0) return;
        var focus = ((SceneTree)Engine.GetMainLoop()).Root.GuiGetFocusOwner();
        var typing = focus is LineEdit or TextEdit;
        bool ctrl = Input.IsKeyPressed(Key.Ctrl), shift = Input.IsKeyPressed(Key.Shift), alt = Input.IsKeyPressed(Key.Alt);
        foreach (var w in _windows)
        {
            var k = w.Chord;
            bool now = !k.IsNone && !typing && Input.IsKeyPressed(k.Key) && ctrl == k.Ctrl && shift == k.Shift && alt == k.Alt;
            if (now && !_down[w])
                try { w.Toggle(); } catch (Exception ex) { _log.Error($"window '{w.Id}' toggle threw", ex); }
            _down[w] = now;
        }
    }

    private bool _captureArmed;
    private void PollCapture()
    {
        // wait until nothing is held (the click that started capture), then take the first key pressed
        var any = AllKeys.Any(Input.IsKeyPressed);
        if (!_captureArmed) { _captureArmed = !any; return; }
        if (!any) return;
        var w = _capturing!;
        _capturing = null; _captureArmed = false;
        if (Input.IsKeyPressed(Key.Escape)) { Changed?.Invoke(); return; }
        var key = AllKeys.First(Input.IsKeyPressed);
        SetKey(w, new KeyChord(key, Input.IsKeyPressed(Key.Ctrl), Input.IsKeyPressed(Key.Shift), Input.IsKeyPressed(Key.Alt)));
        foreach (var x in _windows) _down[x] = true;
    }
}
