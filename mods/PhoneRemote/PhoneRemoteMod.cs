using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Godot;
using MelvorMods;

namespace PhoneRemote;

public sealed class PhoneRemoteMod : IMod
{
    private IModContext _ctx = null!;
    private Settings _s = null!;
    private WebServer _web = null!;
    private PhoneWindow? _win;
    private WebPush _push = null!; private Alerts _alerts = null!;
    private volatile string _state = "{\"ready\":false,\"message\":\"Starting…\"}";
    private readonly ConcurrentQueue<(string Json, TaskCompletionSource<string> Done)> _jobs = new();
    private int _frames;

    public void Initialize(IModContext context)
    {
        _ctx = context;
        _s = Settings.Load(context.DataDirectory); _s.Declare(context.Settings);
        string page;
        using (var st = typeof(PhoneRemoteMod).Assembly.GetManifestResourceStream("page.html")!) using (var r = new StreamReader(st)) page = r.ReadToEnd();
        Alerts.Declare(context.Settings);
        _push = new WebPush(context.DataDirectory); _alerts = new Alerts(context, _s, _push) { PcName = PcName() };
        page = page.Replace("__PC__", PcName());
        _web = new WebServer(_s, page, LoadAssets(), () => _state, Enqueue) { PcName = PcName(), Extra = _alerts.Handle, SignedOutAll = _alerts.Clear, Unpaired = _alerts.Remove };
        _win = new PhoneWindow(context, _s, _web, _alerts);
        context.AddWindow("Phone", _win.Toggle, Key.None, topBarButton: true);
        context.Frame += OnFrame;
        if (_s.AutoStart) { var err = _win.StartServer(); context.Log.Info(err ?? $"Phone Remote on port {_web.Port}"); }
        context.Log.Info("Phone Remote loaded");
    }

    /// <summary>The files that make the page an installable app (embedded in the DLL).</summary>
    private static Dictionary<string, (string Type, byte[] Data)> LoadAssets()
    {
        var map = new Dictionary<string, (string, byte[])>();
        var asm = typeof(PhoneRemoteMod).Assembly;
        void Add(string url, string res, string type) { using var st = asm.GetManifestResourceStream(res); if (st == null) return; using var ms = new MemoryStream(); st.CopyTo(ms); var data = ms.ToArray(); if (url == "/manifest.webmanifest") data = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(data).Replace("__PC__", PcName())); map[url] = (type, data); }
        Add("/manifest.webmanifest", "manifest.webmanifest", "application/manifest+json");
        Add("/sw.js", "sw.js", "text/javascript; charset=utf-8");
        Add("/icon-192.png", "icon-192.png", "image/png"); Add("/icon-512.png", "icon-512.png", "image/png");
        Add("/icon-maskable.png", "icon-maskable.png", "image/png"); Add("/apple-touch-icon.png", "apple-touch-icon.png", "image/png");
        return map;
    }

    /// <summary>The computer's name, for the app's icon label: with a phone app per computer they have to be told apart. Long names are cut.</summary>
    private static string PcName() { string n = System.Environment.MachineName.Split('.')[0]; n = new string(n.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ').ToArray()); return n.Length > 24 ? n[..24] : n.Length == 0 ? "PC" : n; }

    private Task<string> Enqueue(string json) { var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously); _jobs.Enqueue((json, tcs)); return tcs.Task; }

    private void OnFrame()
    {
        ++_frames;
        var bridge = ModServices.Get<IPhoneBridge>();
        while (_jobs.TryDequeue(out var job))
        {
            try { job.Done.SetResult(bridge == null ? "{\"ok\":false,\"msg\":\"Task Queue is not loaded.\"}" : bridge.Command(job.Json)); }
            catch (Exception ex) { job.Done.SetResult("{\"ok\":false,\"msg\":\"" + ex.Message.Replace("\"", "'") + "\"}"); }
        }
        if (_web.Running && _frames % 20 == 0)
        {
            try { _state = bridge == null ? "{\"ready\":false,\"message\":\"Task Queue is not loaded.\"}" : bridge.State(); if (bridge != null && _alerts.Count > 0) _alerts.Evaluate(_state, _web.Connected > 0, System.Environment.TickCount64); }
            catch (Exception ex) { _ctx.Log.Error("phone state failed", ex); }
        }
        if (_frames % 60 == 0) _win?.Refresh();
    }

    public void Shutdown() { _web.Stop(); _win?.Dispose(); }
}

internal static class Net
{
    /// <summary>The addresses a phone could reach this computer on: (address, what it is).</summary>
    public static List<(string Ip, string Label)> Addresses()
    {
        var list = new List<(string, string)>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var ua in ni.GetIPProperties().UnicastAddresses)
            {
                if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var b = ua.Address.GetAddressBytes(); string ip = ua.Address.ToString();
                if (b[0] == 169 && b[1] == 254) continue;
                string label = b[0] == 100 && b[1] >= 64 && b[1] <= 127 ? "Tailscale: works anywhere" : b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ? "home Wi-Fi" : ni.Name;
                list.Add((ip, label));
            }
        }
        return list;
    }
}
