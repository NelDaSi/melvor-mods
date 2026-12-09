using Godot;

namespace MelvorMods.Host;

/// <summary>
/// Dev control channel: drop commands in &lt;home&gt;/control/cmd.txt (one per line) and read &lt;home&gt;/control/result.txt.
///   reload [mod-id]      unload and reload mods from disk
///   screenshot           write control/screenshot.png of the game window
///   toggle &lt;window-id&gt;   same as pressing that window's hotkey (e.g. "task-queue/Task Queue")
///   windows              list registered windows and keys
///   mods                 list loaded mods
///   modstab <0|1|2> [mod]  open the F1 Mods window on a tab (Mods, Hotkeys, Log)
///   modssize <w> <h>     set the F1 Mods window size
///   modsmenu             open the top bar's Mods dropdown (to look at its styling)
///   tree <text>          dump the node holding that text (a Label or Button), its ancestors and its parent's children: for finding where to attach UI
///   modsmenushot         save the open dropdown's image to control/modsmenu.png (use after modsmenu, in the same batch)
/// </summary>
internal sealed class ControlChannel
{
    private readonly string _dir, _cmd, _result;
    private readonly FileLog _log;
    private readonly ModHost _host;
    private readonly WindowRegistry _windows;
    private readonly TopBar _topBar;
    private readonly ModsMenu _menu;
    private readonly Updater _updater;
    private int _frames;

    public ControlChannel(string dir, FileLog log, ModHost host, WindowRegistry windows, TopBar topBar, ModsMenu menu, Updater updater)
    {
        _dir = dir; _log = log; _host = host; _windows = windows; _topBar = topBar; _menu = menu; _updater = updater;
        _cmd = Path.Combine(dir, "cmd.txt"); _result = Path.Combine(dir, "result.txt");
        Directory.CreateDirectory(dir);
    }

    // Commands of one batch run a few frames apart, so a screenshot sees the effect of the command before it.
    private const int GapFrames = 6;
    private readonly Queue<string> _pending = new();
    private readonly List<string> _out = new();
    private int _gap;

    public void Frame()
    {
        _frames++;
        if (_pending.Count == 0)
        {
            if (_frames % 15 != 0 || !File.Exists(_cmd)) return;
            string[] lines;
            try { lines = File.ReadAllLines(_cmd); File.Delete(_cmd); } catch { return; }
            foreach (var l in lines.Select(l => l.Trim()).Where(l => l != "")) _pending.Enqueue(l);
            _gap = 0;
            if (_pending.Count == 0) return;
        }
        if (_gap-- > 0) return;
        var raw = _pending.Dequeue();
        try { _out.Add($"> {raw}"); _out.Add(Run(raw)); }
        catch (Exception ex) { _out.Add("ERROR " + ex); _log.Error($"control command '{raw}' failed", ex); }
        _gap = GapFrames;
        if (_pending.Count == 0)
        {
            _out.Add($"done {DateTime.Now:O}");
            File.WriteAllLines(_result, _out); _out.Clear();
        }
    }

    private static Node? FindText(Node n, string text)
    {
        if ((n is Label l && l.Text == text) || (n is Button b && b.Text == text)) return n;
        foreach (var c in n.GetChildren()) { var r = FindText(c, text); if (r != null) return r; }
        return null;
    }

    private static string Describe(Node n)
    {
        string extra = n is Control c ? $" rect={c.GetGlobalRect()} vis={c.IsVisibleInTree()}" : "";
        string txt = n is Button b ? $" text='{b.Text}'" : n is Label l ? $" text='{l.Text}'" : "";
        return $"{n.GetType().Name}({n.Name}){txt}{extra}";
    }

    /// <summary>The first node showing <paramref name="text"/>, the chain of its ancestors up to the root, and everything inside its parent.</summary>
    private static string DumpAround(string text)
    {
        var hit = FindText(((SceneTree)Engine.GetMainLoop()).Root, text);
        if (hit == null) return $"no node with text '{text}'";
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("node: " + Describe(hit));
        sb.AppendLine("ancestors (nearest first):");
        for (var p = hit.GetParent(); p != null && p.GetParent() != null; p = p.GetParent()) sb.AppendLine("  " + Describe(p));
        var parent = hit.GetParent();
        if (parent != null)
        {
            sb.AppendLine("children of parent:");
            foreach (var ch in parent.GetChildren()) { sb.AppendLine("  " + Describe(ch)); foreach (var g in ch.GetChildren().Take(6)) sb.AppendLine("      " + Describe(g)); }
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Dev: every node under the first node whose C# type name is <paramref name="type"/>, hidden ones too, with scene files and textures.</summary>
    private static string DumpType(string type)
    {
        Node? Find(Node n) { if (n.GetType().Name == type) return n; foreach (var c in n.GetChildren()) { var r = Find(c); if (r != null) return r; } return null; }
        var hit = Find(((SceneTree)Engine.GetMainLoop()).Root);
        if (hit == null) return $"no node of type {type}";
        var sb = new System.Text.StringBuilder();
        void Walk(Node n, int d)
        {
            var extra = (n.SceneFilePath != "" ? " scene=" + n.SceneFilePath : "") + (n is CanvasItem ci ? " vis=" + ci.Visible : "")
                + (n is NinePatchRect np ? " tex=" + np.Texture?.ResourcePath : "") + (n is TextureRect tr ? " tex=" + tr.Texture?.ResourcePath : "")
                + (n is Control g ? $" rect={g.Position}/{g.Size} anch=({g.AnchorLeft},{g.AnchorTop},{g.AnchorRight},{g.AnchorBottom}) off=({g.OffsetLeft},{g.OffsetTop},{g.OffsetRight},{g.OffsetBottom}) layout={g.LayoutMode} pivot={g.PivotOffset} z={g.ZIndex} toplevel={g.TopLevel}" : "")
                + (n is Control c && c.HasThemeStylebox("panel") ? " panel=" + c.GetThemeStylebox("panel").GetType().Name : "");
            sb.AppendLine(new string(' ', d * 2) + n.GetType().Name + "(" + n.Name + ")" + extra);
            if (d < 7) foreach (var ch in n.GetChildren()) Walk(ch, d + 1);
        }
        Walk(hit, 0);
        return sb.ToString().TrimEnd();
    }

    private string Run(string line)
    {
        var parts = line.Split(' ', 2, StringSplitOptions.TrimEntries);
        var arg = parts.Length > 1 ? parts[1] : null;
        switch (parts[0].ToLowerInvariant())
        {
            case "reload": return _host.Reload(string.IsNullOrEmpty(arg) ? null : arg);
            case "update":   // update status | check | now | skip   (dev/test)
                switch (arg) { case "check": _updater.CheckNow(); break; case "now": _updater.UpdateNow(); break; case "skip": _updater.Skip(); break; }
                return $"{_updater.State}: {_updater.Message} (installed '{_updater.Current}', latest '{_updater.Latest}')";
            case "mods": return string.Join(", ", _host.LoadedIds);
            case "subtree": return arg == null ? "usage: subtree <TypeName>" : DumpType(arg);
            case "modstab": return _menu.ShowTabCmd(int.TryParse(arg?.Split(' ')[0], out var tn) ? tn : 0, arg?.Split(' ').Skip(1).FirstOrDefault());
            case "modssize": { var a = (arg ?? "").Split(' '); return a.Length == 2 && float.TryParse(a[0], out var mw) && float.TryParse(a[1], out var mh) ? _menu.SetSizeCmd(mw, mh) : "usage: modssize <width> <height>"; }
            case "modsmenu": return _topBar.OpenModsMenu();
            case "tree": return arg == null ? "usage: tree <text>" : DumpAround(arg);
            case "modsmenushot": return _topBar.SaveModsMenuImage(Path.Combine(_dir, "modsmenu.png"));
            case "windows": return string.Join("; ", _windows.Windows.Select(w => $"{w.Id} [{w.KeyLabel}]"));
            case "toggle":
                if (arg == null || !_windows.TryGet(arg, out var w)) return $"no such window '{arg}'";
                w.Toggle(); return $"toggled {w.Id}";
            case "screenshot":
                {
                    var img = ((SceneTree)Engine.GetMainLoop()).Root.GetTexture().GetImage();
                    var path = Path.Combine(_dir, "screenshot.png");
                    var err = img.SavePng(path);
                    return err == Error.Ok ? $"saved {path} ({img.GetWidth()}x{img.GetHeight()})" : $"screenshot failed: {err}";
                }
            default: return "unknown command";
        }
    }
}
