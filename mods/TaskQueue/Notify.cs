using System.Diagnostics;
using Godot;
using MelvorMods;

namespace TaskQueue;

/// <summary>Tells the player when something worth knowing happens (queue finished, a step failed, the queue paused for safety):
/// a banner in the game, a desktop notification (Windows / macOS / Linux) and an event for the phone page.</summary>
internal sealed class Notifier
{
    private readonly IModContext _ctx;
    private readonly Action _open;
    private CanvasLayer? _layer;
    private PanelContainer? _banner;
    private Label? _title, _text;
    private ulong _shownAt;
    /// <summary>Seeded from the clock so ids keep rising across game restarts and mod reloads: an open phone page remembers the
    /// last id it saw and would otherwise skip the first event after a restart (its id would be lower again).</summary>
    private int _nextId = (int)Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000);
    /// <summary>Recent events for the phone page (it shows the ones newer than the last it saw).</summary>
    public readonly List<(int Id, DateTime At, string Title, string Text, bool Bad)> Recent = new();

    public Notifier(IModContext ctx, Action openWindow)
    {
        _ctx = ctx; _open = openWindow;
        ctx.Settings.Toggle("notify_game", "Banner in the game", "Show a banner at the top of the game when the queue finishes, a step fails or the queue pauses for safety.", true);
        ctx.Settings.Toggle("notify_os", "Desktop notification", "Also send a notification to Windows / macOS / Linux, so you see it while you are in another program.", true);
        ctx.Settings.Toggle("notify_steps", "Also for every finished step", "Not only when the whole queue finishes: also each time a step is done.", false);
        ctx.Frame += OnFrame;
    }

    public void Dispose() { if (_layer != null && GodotObject.IsInstanceValid(_layer)) _layer.QueueFree(); _layer = null; }

    /// <summary>bad = something went wrong (failed, died, safety pause). step = a single finished step (only shown with "notify_steps").</summary>
    public void Send(string title, string text, bool bad, bool step = false)
    {
        if (step && !_ctx.Settings.GetBool("notify_steps")) return;
        Recent.Add((++_nextId, DateTime.Now, title, text, bad)); if (Recent.Count > 20) Recent.RemoveAt(0);
        _ctx.Log.Info($"notify: {title}: {text}");
        if (_ctx.Settings.GetBool("notify_game")) ShowBanner(title, text, bad);
        if (_ctx.Settings.GetBool("notify_os")) Desktop(title, text);
    }

    private void ShowBanner(string title, string text, bool bad)
    {
        try
        {
            if (_layer == null || !GodotObject.IsInstanceValid(_layer)) Build();
            _title!.Text = title; _text!.Text = text;
            _title.AddThemeColorOverride("font_color", bad ? new Color(0.55f, 0.15f, 0.10f) : new Color(0.16f, 0.14f, 0.09f));
            _banner!.Visible = true; _shownAt = Time.GetTicksMsec();
        }
        catch (Exception ex) { Diag.Swallowed("Notify.Banner", ex); }
    }

    private void Build()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        _layer = new CanvasLayer { Layer = 120 };
        var holder = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide); holder.AddThemeConstantOverride("margin_top", 96);
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; holder.AddChild(center);
        _banner = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand, TooltipText = "Click to open the Task Queue" };
        var sb = new StyleBoxFlat { BgColor = new Color(0.94f, 0.90f, 0.81f), BorderColor = new Color(0.55f, 0.43f, 0.18f), ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 10, ContentMarginBottom = 10 };
        sb.SetBorderWidthAll(2); sb.SetCornerRadiusAll(8);
        _banner.AddThemeStyleboxOverride("panel", sb);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 2);
        var bold = ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Bold.ttf");
        var medium = ResourceLoader.Load<Font>("res://Assets/Fonts/Default/Static/Default_Medium.ttf");
        _title = new Label(); if (bold != null) _title.AddThemeFontOverride("font", bold); _title.AddThemeFontSizeOverride("font_size", 16);
        _text = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(360, 0) }; if (medium != null) _text.AddThemeFontOverride("font", medium);
        _text.AddThemeFontSizeOverride("font_size", 14); _text.AddThemeColorOverride("font_color", new Color(0.25f, 0.22f, 0.16f));
        box.AddChild(_title); box.AddChild(_text); _banner.AddChild(box);
        _banner.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) { _banner.Visible = false; _open(); } };
        center.AddChild(_banner); _layer.AddChild(holder); root.AddChild(_layer);
    }

    private void OnFrame()
    {
        if (_banner != null && GodotObject.IsInstanceValid(_banner) && _banner.Visible && Time.GetTicksMsec() - _shownAt > 8000) _banner.Visible = false;
    }

    /// <summary>A notification from the operating system. Fire and forget; any failure only goes to the log.</summary>
    private void Desktop(string title, string text)
    {
        try
        {
            ProcessStartInfo psi;
            if (OperatingSystem.IsWindows())
            {
                // XML-escaped for the toast, then '' for PowerShell's single-quoted string. The script goes in as
                // -EncodedCommand (UTF-16 base64): passed as -Command its double quotes were stripped on the way.
                static string X(string s) => System.Security.SecurityElement.Escape(s).Replace("'", "''");
                var script = "[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] > $null\n" +
                    "[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] > $null\n" +
                    "$x = New-Object Windows.Data.Xml.Dom.XmlDocument\n" +
                    $"$x.LoadXml('<toast><visual><binding template=\"ToastGeneric\"><text>Melvor: {X(title)}</text><text>{X(text)}</text></binding></visual></toast>')\n" +
                    "[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\\WindowsPowerShell\\v1.0\\powershell.exe').Show([Windows.UI.Notifications.ToastNotification]::new($x))";
                psi = new ProcessStartInfo("powershell.exe") { CreateNoWindow = true, UseShellExecute = false };
                foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand", Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)) }) psi.ArgumentList.Add(a);
            }
            else if (OperatingSystem.IsMacOS())
            {
                static string Q(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
                psi = new ProcessStartInfo("osascript") { UseShellExecute = false };
                psi.ArgumentList.Add("-e"); psi.ArgumentList.Add($"display notification \"{Q(text)}\" with title \"Melvor: {Q(title)}\" sound name \"Glass\"");
            }
            else
            {
                psi = new ProcessStartInfo("notify-send") { UseShellExecute = false };
                psi.ArgumentList.Add("Melvor: " + title); psi.ArgumentList.Add(text);
            }
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) { _ctx.Log.Warn("desktop notification failed: " + ex.Message); }
    }
}
