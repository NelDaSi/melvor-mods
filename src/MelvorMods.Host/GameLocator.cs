using System.Reflection;
using Godot;

namespace MelvorMods.Host;

/// <summary>Finds the live Game object: GameView node in the scene tree -> its field of type Game. Cached; re-searched at most once a second while missing.</summary>
internal static class GameLocator
{
    private static Node? _view;
    private static FieldInfo? _field;
    private static ulong _lastSearchMs;

    public static object? Current
    {
        get
        {
            try
            {
                if (_view == null || !GodotObject.IsInstanceValid(_view) || !_view.IsInsideTree())
                {
                    _view = null;
                    var now = Time.GetTicksMsec();
                    if (now - _lastSearchMs < 1000) return null;
                    _lastSearchMs = now;
                    _view = Find(((SceneTree)Engine.GetMainLoop()).Root);
                    if (_view == null) return null;
                    _field = null;
                }
                if (_field == null)
                    for (var t = _view.GetType(); t != null && _field == null; t = t.BaseType)
                        _field = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                            .FirstOrDefault(f => f.FieldType.FullName == "GamesByMalcs.Melvor2.Game");
                return _field?.GetValue(_view);
            }
            catch { return null; }
        }
    }

    private static Node? Find(Node n)
    {
        if (n.GetType().FullName == "GamesByMalcs.Melvor2.GameMenus.GameView") return n;
        foreach (var c in n.GetChildren())
        {
            var r = Find(c);
            if (r != null) return r;
        }
        return null;
    }
}
