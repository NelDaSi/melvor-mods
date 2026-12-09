using System.Reflection;
using Godot;

namespace MelvorMods.Host;

/// <summary>
/// Shows mod content the way the game shows its own dialogs: inside the game's PauseMenu overlay (its darkened backdrop),
/// replacing whatever the pause menu was showing, with the game's appear animation, and returning to the pause menu on close.
/// Falls back to a plain overlay if the game's pause menu cannot be found.
/// </summary>
internal static class GameModal
{
    private sealed class Entry { public Control Content = null!; public Control Container = null!; public Node? Menu; public bool WasOpen; public Action? Closed; public CanvasLayer? Layer; }
    private static Entry? _cur;
    private static int _sweep;

    public static bool IsOpen(Control content) => _cur?.Content == content;

    private static Node? FindByType(Node n, string typeName)
    {
        if (n.GetType().Name == typeName) return n;
        foreach (var c in n.GetChildren()) { var r = FindByType(c, typeName); if (r != null) return r; }
        return null;
    }

    private static Node? FindMenu()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var scope = root.FindChild(GameLocator.Current != null ? "GameView" : "MainMenuView", true, false);
        return scope == null ? null : FindByType(scope, "PauseMenu");
    }

    public static void Open(Control content, Action? closed)
    {
        bool wasOpen = false;
        if (_cur != null) { wasOpen = _cur.WasOpen; Finish(_cur, restoreMenu: false); }
        var e = new Entry { Content = content, Closed = closed };
        var menu = FindMenu() as Control;
        var box = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        box.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        box.AddChild(center);
        box.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _cur == e) Close(content); };
        e.Container = box;
        if (menu != null)
        {
            e.Menu = menu; e.WasOpen = wasOpen || menu.IsVisibleInTree();
            foreach (var n in new[] { "Options", "Settings", "SkipOnboardingContainer", "SurveyContainer" })
                if (menu.GetNodeOrNull<Control>(n) is { } c) c.Visible = false;
            menu.Visible = true;
            menu.AddChild(box);
        }
        else
        {
            e.Layer = new CanvasLayer { Layer = 100 };
            var dim = new ColorRect { Color = new Color(0, 0, 0, 0.75f), MouseFilter = Control.MouseFilterEnum.Ignore };
            dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            e.Layer.AddChild(dim); e.Layer.AddChild(box);
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(e.Layer);
        }
        content.Theme ??= GameStyle.ModTheme();
        GameStyle.ThemeTooltips();
        center.AddChild(content);
        _cur = e;
        Animate(content);
    }

    /// <summary>The game's popup appear animation: slide up 32px and fade in over 0.2s (Sine, ease out).</summary>
    private static void Animate(Control c)
    {
        c.OffsetTransformEnabled = true;
        c.OffsetTransformPosition = new Vector2(0, 32);
        c.Modulate = new Color(c.Modulate.R, c.Modulate.G, c.Modulate.B, 0f);
        var t = c.CreateTween().SetParallel(true).SetPauseMode(Tween.TweenPauseMode.Process); // runs even when the game has paused the tree (e.g. mid-combat)
        t.TweenProperty(c, "offset_transform_position", new Vector2(0, 0), 0.2).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        t.TweenProperty(c, "modulate:a", 1f, 0.2).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    public static void Close(Control content)
    {
        if (_cur != null && _cur.Content == content) Finish(_cur, restoreMenu: true);
    }

    private static void Finish(Entry e, bool restoreMenu)
    {
        if (_cur == e) _cur = null;
        if (GodotObject.IsInstanceValid(e.Content) && e.Content.GetParent() != null) e.Content.GetParent().RemoveChild(e.Content);
        if (GodotObject.IsInstanceValid(e.Container)) { e.Container.GetParent()?.RemoveChild(e.Container); e.Container.QueueFree(); }
        if (e.Layer != null && GodotObject.IsInstanceValid(e.Layer)) { e.Layer.GetParent()?.RemoveChild(e.Layer); e.Layer.QueueFree(); }
        if (restoreMenu && e.Menu is Control m && GodotObject.IsInstanceValid(m))
        {
            if (e.WasOpen) m.GetType().GetMethod("Open", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes)?.Invoke(m, null);
            else m.Visible = false;
        }
        try { e.Closed?.Invoke(); } catch { }
    }

    /// <summary>Per frame: if the game closed its pause menu under us (Esc), clean up.</summary>
    public static void Frame()
    {
        var e = _cur;
        if (e == null) return;
        if (++_sweep % 12 == 0 && GodotObject.IsInstanceValid(e.Content)) GameStyle.SweepTooltips(e.Content);
        if (e.Menu is Control m && (!GodotObject.IsInstanceValid(m) || !m.IsVisibleInTree())) Finish(e, restoreMenu: false);
        else if (e.Menu == null && !GodotObject.IsInstanceValid(e.Layer)) Finish(e, restoreMenu: false);
    }
}
