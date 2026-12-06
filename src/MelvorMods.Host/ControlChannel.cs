using Godot;

namespace MelvorMods.Host;

/// <summary>
/// Dev control channel: drop commands in &lt;home&gt;/control/cmd.txt (one per line) and read &lt;home&gt;/control/result.txt.
///   reload [mod-id]      unload and reload mods from disk
///   screenshot           write control/screenshot.png of the game window
///   toggle &lt;window-id&gt;   same as pressing that window's hotkey (e.g. "task-queue/Task Queue")
///   windows              list registered windows and keys
///   mods                 list loaded mods
/// </summary>
internal sealed class ControlChannel
{
    private readonly string _dir, _cmd, _result;
    private readonly FileLog _log;
    private readonly ModHost _host;
    private readonly WindowRegistry _windows;
    private int _frames;

    public ControlChannel(string dir, FileLog log, ModHost host, WindowRegistry windows)
    {
        _dir = dir; _log = log; _host = host; _windows = windows;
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

    private string Run(string line)
    {
        var parts = line.Split(' ', 2, StringSplitOptions.TrimEntries);
        var arg = parts.Length > 1 ? parts[1] : null;
        switch (parts[0].ToLowerInvariant())
        {
            case "reload": return _host.Reload(string.IsNullOrEmpty(arg) ? null : arg);
            case "mods": return string.Join(", ", _host.LoadedIds);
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
