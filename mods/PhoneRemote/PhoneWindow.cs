using System.Net;
using Godot;
using MelvorMods;
using Net.Codecrete.QrCodeGenerator;

namespace PhoneRemote;

/// <summary>The window on the PC: pick the network, start the server, scan the code with the phone.</summary>
internal sealed class PhoneWindow
{
    private readonly IModContext _ctx; private readonly Settings _s; private readonly WebServer _web;
    private Control? _panel;
    private OptionButton _net = null!; private Button _startStop = null!;
    private TextureRect _qr = null!; private Label _scanTitle = null!, _scanHint = null!, _url = null!, _code = null!, _phones = null!, _msg = null!;
    private readonly Alerts _alerts; private Label _tlsLine = null!; private int _tlsRun; private string? _tlsError; private bool _tlsWorking;
    private Button _newCode = null!; private HBoxContainer _copyRow = null!;
    private List<(string Ip, string Label)> _addrs = new();
    private static readonly Color Cream = new(0.93f, 0.89f, 0.78f), Muted = new(0.66f, 0.64f, 0.58f), Gold = new(0.95f, 0.78f, 0.35f);

    public PhoneWindow(IModContext ctx, Settings s, WebServer web, Alerts alerts) { _ctx = ctx; _s = s; _web = web; _alerts = alerts; web.Changed += () => { if (Visible) Refresh(); }; }

    public bool Visible => _panel != null && GodotObject.IsInstanceValid(_panel) && _ctx.GameStyle.IsModalOpen(_panel);
    public void Dispose() { if (_panel != null && GodotObject.IsInstanceValid(_panel)) { _ctx.GameStyle.CloseModal(_panel); _panel.QueueFree(); } _panel = null; }

    public void Toggle()
    {
        Ensure();
        if (Visible) _ctx.GameStyle.CloseModal(_panel!);
        else { FillNetworks(); Refresh(); _ctx.GameStyle.OpenModal(_panel!); }
    }

    /// <summary>Start listening on the chosen address (or the saved one). Returns an error text, or null.</summary>
    public string? StartServer()
    {
        _addrs = Net.Addresses();
        string ip = _addrs.Any(a => a.Ip == _s.Ip) ? _s.Ip : (_addrs.FirstOrDefault(a => a.Label.StartsWith("home")).Ip ?? _addrs.FirstOrDefault().Ip ?? "");
        if (ip == "") return "No network found.";
        _s.Ip = ip; _s.Save();
        _web.SetCertificate(null, ""); _tlsError = null; _tlsWorking = false; int run = ++_tlsRun;
        string? err = _web.Start(IPAddress.Parse(ip), _s.Port);
        if (err == null && _s.Https && _addrs.Any(a => a.Ip == ip && a.Label.StartsWith("Tailscale")))
        {   // the certificate comes from Tailscale (slow the first time): get it off the game's thread, then switch the server to HTTPS
            _tlsWorking = true; string dir = _ctx.DataDirectory;
            _ = Task.Run(() =>
            {
                var res = TailscaleCert.Get(dir);
                if (run != _tlsRun) { res.Cert?.Dispose(); return; }
                _tlsWorking = false; _tlsError = res.Error; if (res.Cert != null) _web.SetCertificate(res.Cert, res.Host);
            });
        }
        return err;
    }

    /// <summary>The address a phone opens: https and the Tailscale name when HTTPS is on, otherwise http and the IP.</summary>
    private string Address() => _web.Https ? $"https://{_web.Host}:{_web.Port}/" : $"http://{_s.Ip}:{_web.Port}/";

    private void FillNetworks()
    {
        _addrs = Net.Addresses(); _net.Clear();
        foreach (var a in _addrs) _net.AddItem($"{a.Ip}  ({a.Label})");
        int sel = _addrs.FindIndex(a => a.Ip == _s.Ip); if (sel < 0) sel = Math.Max(0, _addrs.FindIndex(a => a.Label.StartsWith("home")));
        if (_addrs.Count > 0) _net.Select(Math.Max(0, sel));
    }

    private Label Text(string t, int size = 14, Color? c = null, bool wrap = true)
    {
        var l = new Label { Text = t, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off, CustomMinimumSize = new Vector2(wrap ? 300 : 0, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", c ?? Cream); return l;
    }

    private void Ensure()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel)) return;
        var gs = _ctx.GameStyle;
        var holder = new VBoxContainer { CustomMinimumSize = new Vector2(640, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        holder.AddThemeConstantOverride("separation", -18);
        var ribbonRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; ribbonRow.AddChild(gs.Ribbon("Phone Remote")); holder.AddChild(ribbonRow);
        var back = new PanelContainer(); back.AddThemeStyleboxOverride("panel", gs.Backing());
        var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", gs.Panel());
        var margin = new MarginContainer(); foreach (var side in new[] { "left", "right", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18); margin.AddThemeConstantOverride("margin_top", 24);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 10);

        var head = new HBoxContainer(); var close = gs.CloseButton(); close.Pressed += Toggle;
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); head.AddChild(close); box.AddChild(head);
        box.AddChild(Text("See what your character is doing and control the Task Queue from your phone's browser. The game keeps running on this computer.", 14, Muted));

        var netRow = new HBoxContainer(); netRow.AddThemeConstantOverride("separation", 8);
        netRow.AddChild(Text("Network:", 14, Cream, false));
        _net = gs.Button(new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(280, 36) });
        _net.ItemSelected += i => { if (i >= 0 && i < _addrs.Count) { _s.Ip = _addrs[(int)i].Ip; _s.Save(); if (_web.Running) _msg.Text = StartServer() ?? ""; Refresh(); } };
        _startStop = gs.Button(new Button { Text = "Start", CustomMinimumSize = new Vector2(90, 36) });
        _startStop.Pressed += () => { if (_web.Running) _web.Stop(); else { if (_net.Selected >= 0 && _net.Selected < _addrs.Count) { _s.Ip = _addrs[_net.Selected].Ip; _s.Save(); } _msg.Text = StartServer() ?? ""; } Refresh(); };
        netRow.AddChild(_net); netRow.AddChild(_startStop); box.AddChild(netRow);

        var scan = new HBoxContainer(); scan.AddThemeConstantOverride("separation", 16);
        _qr = new TextureRect { CustomMinimumSize = new Vector2(190, 190), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspect, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; right.AddThemeConstantOverride("separation", 6);
        _scanTitle = Text("Scan with your phone's camera", 17); _scanHint = Text("", 13, Muted); _tlsLine = Text("", 13, Muted);
        _url = Text("", 12, Gold); _code = Text("", 15, Gold);
        _newCode = gs.Button(new Button { Text = "New code", CustomMinimumSize = new Vector2(0, 32) }); _newCode.Pressed += () => _web.NewCode();
        _copyRow = new HBoxContainer(); _copyRow.AddThemeConstantOverride("separation", 8);
        var copyCode = gs.Button(new Button { Text = "Copy code", CustomMinimumSize = new Vector2(0, 32), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = "Copy the pairing code, to paste it on the phone (message it to yourself, or type it in the app)" });
        copyCode.Pressed += () => { if (_web.CodeValid) { DisplayServer.ClipboardSet(_web.Code); _msg.Text = "Code copied."; } };
        var copyUrl = gs.Button(new Button { Text = "Copy address", CustomMinimumSize = new Vector2(0, 32), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = "Copy the page address" });
        copyUrl.Pressed += () => { DisplayServer.ClipboardSet(Address()); _msg.Text = "Address copied."; };
        _copyRow.AddChild(copyCode); _copyRow.AddChild(copyUrl);
        right.AddChild(_scanTitle); right.AddChild(_scanHint); right.AddChild(_tlsLine); right.AddChild(_url); right.AddChild(_code); right.AddChild(_copyRow); right.AddChild(_newCode);
        scan.AddChild(_qr); scan.AddChild(right); box.AddChild(scan);

        box.AddChild(Text("Allow phone controls, start with the game and the port are in the Mods window, on the Phone Remote page.", 12, Muted));

        var foot = new HBoxContainer(); _phones = Text("", 13, Muted); var signOut = gs.Button(new Button { Text = "Sign out all phones" });
        signOut.Pressed += () => { _web.SignOutAll(); Refresh(); };
        foot.AddChild(_phones); foot.AddChild(signOut); box.AddChild(foot);
        _msg = Text("", 13, new Color(1f, 0.6f, 0.5f)); box.AddChild(_msg);
        box.AddChild(Text("Away from home: install Tailscale (free) on this computer and the phone, sign in to the same account, then pick the Tailscale address above. The computer must stay on and awake with the game running. If the phone cannot open the page, your firewall may be blocking port 48731 (macOS asks to let the game accept connections: allow it; on Linux open the port, e.g. firewall-cmd --add-port=48731/tcp).", 12, Muted));

        margin.AddChild(box); panel.AddChild(margin); back.AddChild(panel); holder.AddChild(back);
        _panel = holder;
    }

    public void Refresh()
    {
        if (_panel == null || !GodotObject.IsInstanceValid(_panel)) return;
        bool on = _web.Running;
        _startStop.Text = on ? "Stop" : "Start";
        _qr.Visible = on; _url.Visible = on; _tlsLine.Visible = on; _code.Visible = on; _copyRow.Visible = on; _newCode.Visible = on;
        if (!on)
        {
            _scanTitle.Text = "Not running"; _scanHint.Text = "Pick the network your phone is on and press Start. Home Wi-Fi works with nothing else installed.";
        }
        else
        {
            string url = Address();
            _scanTitle.Text = "Scan with your phone's camera";
            _scanHint.Text = _addrs.FirstOrDefault(a => a.Ip == _s.Ip).Label?.StartsWith("Tailscale") == true ? "Tailscale: works at home and away while Tailscale is on, on this computer and the phone." : "Your phone must be on the same Wi-Fi as this computer.";
            _url.Text = url; _code.Text = _web.CodeValid ? "Code: " + _web.Code : "The code expired. Press New code.";
            _qr.Texture = MakeQr(url + "?c=" + _web.Code);
        }
        bool ts = _addrs.FirstOrDefault(a => a.Ip == _s.Ip).Label?.StartsWith("Tailscale") == true;
        _tlsLine.Text = !on ? "" : _web.Https ? "HTTPS is on: alerts and the offline app work." : _tlsWorking ? "Getting an HTTPS certificate from Tailscale…" : !ts ? "Plain http (pick the Tailscale address for HTTPS and alerts)." : !_s.Https ? "HTTPS is switched off in the Mods window." : _tlsError != null ? "HTTPS is off: " + _tlsError : "";
        _phones.Text = $"Phones connected now: {_web.Connected}  (signed in: {_s.Sessions.Count}, alerts on: {_alerts.Count})";
    }

    private string _qrFor = ""; private Texture2D? _qrTex;
    private Texture2D MakeQr(string text)
    {
        if (_qrFor == text && _qrTex != null) return _qrTex;
        var qr = QrCode.EncodeText(text, QrCode.Ecc.Medium); int n = qr.Size, scale = 6, quiet = 3, px = (n + quiet * 2) * scale;
        var img = Image.CreateEmpty(px, px, false, Image.Format.L8); img.Fill(Colors.White);
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            if (qr.GetModule(x, y)) for (int dy = 0; dy < scale; dy++) for (int dx = 0; dx < scale; dx++) img.SetPixel((x + quiet) * scale + dx, (y + quiet) * scale + dy, Colors.Black);
        _qrFor = text; return _qrTex = ImageTexture.CreateFromImage(img);
    }
}
