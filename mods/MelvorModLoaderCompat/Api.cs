using Godot;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.GameMenus;

namespace MelvorModLoader;

/// <summary>Mod entry point of the Nexus loader's API.</summary>
public interface IMod
{
    void OnLoad(ModContext ctx);
}

public readonly record struct KeyChord(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    public bool IsNone => Key == Key.None;
    public override string ToString()
    {
        if (IsNone) return "Off";
        return (Ctrl ? "Ctrl+" : "") + (Shift ? "Shift+" : "") + (Alt ? "Alt+" : "") + OS.GetKeycodeString(Key);
    }
    public static KeyChord Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text == "Off") return default;
        bool c = false, s = false, a = false; Key k = Key.None;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": c = true; break;
                case "shift": s = true; break;
                case "alt": a = true; break;
                default: k = OS.FindKeycodeFromString(part); break;
            }
        }
        return new KeyChord(k, c, s, a);
    }
}

public sealed class ModWindow
{
    private readonly Action _toggle;
    internal ModWindow(string id, string mod, string title, KeyChord def, Action toggle)
    { Id = id; Mod = mod; Title = title; DefaultKey = def; Key = def; _toggle = toggle; }
    public string Id { get; }
    public string Mod { get; }
    public string Title { get; }
    public KeyChord DefaultKey { get; }
    public KeyChord Key { get; internal set; }
    public string KeyLabel => Key.ToString();
    public event Action? Changed;
    public void Press() => _toggle();
    internal void RaiseChanged() => Changed?.Invoke();
}

public sealed class ModContext
{
    private readonly Action<string> _log;
    private readonly WindowRegistry _windows;
    internal ModContext(string name, string dir, Action<string> log, WindowRegistry windows)
    { Name = name; Directory = dir; _log = log; _windows = windows; }
    public string Name { get; }
    public string Directory { get; }
    public SceneTree Tree => (SceneTree)Engine.GetMainLoop();
    public void Log(string message) => _log($"[{Name}] {message}");
    public ModWindow AddWindow(string title, Action toggle, Key defaultKey) => _windows.Add(Name, title, toggle, defaultKey);
    public event Action? Frame;
    internal void RaiseFrame() => Frame?.Invoke();
}

public static class GameAccess
{
    private static Node? _cachedView;

    /// <summary>Depth-first search for the first node of type T below <paramref name="root"/> (default: scene root).</summary>
    public static T? FindNode<T>(Node? root = null) where T : Node
    {
        root ??= ((SceneTree)Engine.GetMainLoop()).Root;
        if (root is T t) return t;
        foreach (var child in root.GetChildren())
        {
            var r = FindNode<T>(child);
            if (r != null) return r;
        }
        return null;
    }

    public static GameView? FindGameView()
    {
        if (_cachedView != null && GodotObject.IsInstanceValid(_cachedView) && _cachedView.IsInsideTree()) return (GameView)_cachedView;
        var v = FindNode<GameView>();
        _cachedView = v;
        return v;
    }

    private static System.Reflection.FieldInfo? _gameField;
    public static Game? CurrentGame
    {
        get
        {
            var view = FindGameView();
            if (view == null) return null;
            if (_gameField == null)
                for (var t = view.GetType(); t != null && _gameField == null; t = t.BaseType)
                    _gameField = t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)
                        .FirstOrDefault(f => typeof(Game).IsAssignableFrom(f.FieldType));
            return _gameField?.GetValue(view) as Game;
        }
    }

    /// <summary>Offline-progress calculation running. Not detected yet.</summary>
    public static bool IsComputingOffline => false;
}
