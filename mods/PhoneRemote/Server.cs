using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography;
using System.Text;

namespace PhoneRemote;

/// <summary>A tiny HTTP server for the phone page. One connection, one request, then closed. Pairing by one-time code, then a bearer token.</summary>
internal sealed class WebServer
{
    private readonly Settings _s;
    private readonly Func<string> _state;
    private readonly Func<string, Task<string>> _command;
    private readonly string _page;
    private readonly IReadOnlyDictionary<string, (string Type, byte[] Data)> _assets;
    private TcpListener? _listener; private CancellationTokenSource? _cts;
    private readonly ConcurrentDictionary<string, long> _seen = new();   // token hash -> last request (ticks ms)
    private int _badTries; private long _lockUntil;

    public string Code { get; private set; } = "";
    private long _codeExpires;
    public bool Running => _listener != null;
    public int Port { get; private set; }
    public Action? Changed;
    /// <summary>This computer's name, sent with the state so the app can label it.</summary>
    public string PcName { get; set; } = "";
    /// <summary>The app (one home-screen icon) may be loaded from one computer and talk to others: every answer allows that. Safe because nothing is authorised by cookie: each request needs the bearer token from pairing.</summary>
    private const string Cors = "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: Authorization, Content-Type\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Private-Network: true\r\nAccess-Control-Max-Age: 600\r\n";
    /// <summary>Extra authenticated endpoints (alerts): path, body, the phone's token hash -> status and JSON, or null when the path is not theirs.</summary>
    public Func<string, string, string, Task<(int Status, string Json)?>>? Extra;
    private volatile X509Certificate2? _cert;
    /// <summary>The name the HTTPS certificate is for (shown in the address), once HTTPS is on.</summary>
    public string Host { get; private set; } = "";
    public bool Https => _cert != null;
    /// <summary>Turn HTTPS on: new connections are served over TLS with this certificate.</summary>
    public void SetCertificate(X509Certificate2? cert, string host) { _cert = cert; Host = cert == null ? "" : host; Changed?.Invoke(); }

    public WebServer(Settings s, string page, IReadOnlyDictionary<string, (string Type, byte[] Data)> assets, Func<string> state, Func<string, Task<string>> command) { _s = s; _page = page; _assets = assets; _state = state; _command = command; NewCode(); }

    public void NewCode()
    {
        // 10 characters from an alphabet without look-alikes (no 0/O, 1/I/L): easy to read off the screen and type on a phone
        const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        Code = string.Concat(Enumerable.Range(0, 10).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]));
        _codeExpires = Environment.TickCount64 + 10 * 60 * 1000; Changed?.Invoke();
    }
    public bool CodeValid => Environment.TickCount64 < _codeExpires;
    public int Connected => _seen.Count(kv => Environment.TickCount64 - kv.Value < 15000);

    /// <summary>Start listening on the address. Tries the next ports when one is taken. Returns an error text or null.</summary>
    public string? Start(IPAddress ip, int port)
    {
        Stop();
        for (int p = port; p < port + 20; p++)
        {
            try { var l = new TcpListener(ip, p); l.Start(); _listener = l; Port = p; break; }
            catch (SocketException) { }
        }
        if (_listener == null) return "Could not open a port on " + ip;
        _cts = new CancellationTokenSource(); var tok = _cts.Token; var lis = _listener;
        _ = Task.Run(async () =>
        {
            while (!tok.IsCancellationRequested)
            {
                try { var c = await lis.AcceptTcpClientAsync(tok); _ = Task.Run(() => Handle(c, tok)); }
                catch { if (tok.IsCancellationRequested) break; await Task.Delay(100); }
            }
        });
        Changed?.Invoke(); return null;
    }

    public void Stop() { try { _cts?.Cancel(); _listener?.Stop(); } catch { } _listener = null; _cts = null; Changed?.Invoke(); }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private async Task Handle(TcpClient c, CancellationToken ct)
    {
        using var _ = c;
        try
        {
            c.ReceiveTimeout = c.SendTimeout = 8000;
            Stream stream = c.GetStream();
            if (_cert is { } cert)
            {
                var ssl = new SslStream(stream, false);
                using var hs = CancellationTokenSource.CreateLinkedTokenSource(ct); hs.CancelAfter(8000);
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = cert, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, hs.Token);
                stream = ssl;
            }
            var buf = new byte[65536]; int len = 0, headEnd = -1;
            while (headEnd < 0 && len < buf.Length)
            {
                int n = await stream.ReadAsync(buf.AsMemory(len, buf.Length - len), ct); if (n <= 0) return; len += n;
                headEnd = Encoding.ASCII.GetString(buf, 0, len).IndexOf("\r\n\r\n", StringComparison.Ordinal);
            }
            if (headEnd < 0) return;
            var head = Encoding.ASCII.GetString(buf, 0, headEnd).Split("\r\n");
            var first = head[0].Split(' '); if (first.Length < 2) return;
            string method = first[0], path = first[1].Split('?')[0];
            var headers = head.Skip(1).Select(h => h.Split(':', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0].Trim().ToLowerInvariant(), p => p[1].Trim());
            int contentLen = headers.TryGetValue("content-length", out var cl) && int.TryParse(cl, out var n2) ? Math.Min(n2, 60000) : 0;
            int have = len - (headEnd + 4);
            while (have < contentLen) { int n = await stream.ReadAsync(buf.AsMemory(len, Math.Min(buf.Length - len, contentLen - have)), ct); if (n <= 0) break; len += n; have += n; }
            string body = Encoding.UTF8.GetString(buf, headEnd + 4, Math.Min(have, contentLen));

            if (method == "OPTIONS")
            {   // the browser's check before a request from the app's page to this computer
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\n" + Cors + "Content-Length: 0\r\nConnection: close\r\n\r\n"), ct); return;
            }
            if (method == "GET" && _assets.TryGetValue(path, out var asset))
            {   // the app files: manifest, service worker, icons
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {asset.Type}\r\nContent-Length: {asset.Data.Length}\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n"), ct);
                await stream.WriteAsync(asset.Data, ct); return;
            }
            if (method == "GET" && path == "/api/stream") { await Stream(stream, headers, ct); return; }

            (int status, string type, string text) res;
            if (method == "GET" && (path == "/" || path == "/index.html")) res = (200, "text/html; charset=utf-8", _page);
            else if (method == "POST" && path == "/api/pair") res = Pair(body);
            else if (path.StartsWith("/api/"))
            {
                string? tok = null;
                if (headers.TryGetValue("authorization", out var auth) && auth.StartsWith("Bearer ")) tok = auth[7..];
                string h = tok == null ? "" : Hash(tok);
                if (h == "" || !_s.Sessions.Contains(h)) res = (401, "application/json", "{\"ok\":false,\"msg\":\"Not paired. Scan the code on the PC again.\"}");
                else
                {
                    _seen[h] = Environment.TickCount64;
                    if (method == "POST" && path == "/api/unpair")
                    {
                        _s.Sessions.Remove(h); _s.Save(); _seen.TryRemove(h, out long _unused); Unpaired?.Invoke(h);
                        res = (200, "application/json", "{\"ok\":true,\"msg\":\"This phone is unpaired.\"}");
                    }
                    else if (Extra != null && path.StartsWith("/api/push/") && await Extra(path, body, h) is { } ex) res = (ex.Status, "application/json", ex.Json);
                    else if (method == "GET" && path == "/api/state") res = (200, "application/json", WithFlags(_state()));
                    else if (method == "POST" && path == "/api/cmd")
                    {
                        if (!_s.Controls) res = (200, "application/json", "{\"ok\":false,\"msg\":\"Controls are off. On the PC, switch on 'Allow phone controls' in the Mods window.\"}");
                        else
                        {
                            var task = _command(body);
                            res = await Task.WhenAny(task, Task.Delay(6000, ct)) == task ? (200, "application/json", await task) : (200, "application/json", "{\"ok\":false,\"msg\":\"The game did not answer in time.\"}");
                        }
                    }
                    else res = (404, "text/plain", "not found");
                }
            }
            else res = (404, "text/plain", "not found");

            var bytes = Encoding.UTF8.GetBytes(res.text);
            var hdr = $"HTTP/1.1 {res.status} {(res.status == 200 ? "OK" : res.status == 401 ? "Unauthorized" : res.status == 403 ? "Forbidden" : "Not Found")}\r\nContent-Type: {res.type}\r\nContent-Length: {bytes.Length}\r\nCache-Control: no-store\r\n{Cors}Connection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(hdr), ct); await stream.WriteAsync(bytes, ct);
        }
        catch { }
    }

    /// <summary>Server-Sent Events: the page keeps one connection open and the game's state is pushed to it when it changes (at most about once a second), with a ping every 15 s so a dead connection is noticed.</summary>
    private async Task Stream(Stream stream, Dictionary<string, string> headers, CancellationToken ct)
    {
        string? tok = null;
        if (headers.TryGetValue("authorization", out var auth) && auth.StartsWith("Bearer ")) tok = auth[7..];
        string h = tok == null ? "" : Hash(tok);
        if (h == "" || !_s.Sessions.Contains(h))
        {
            const string msg = "{\"ok\":false,\"msg\":\"Not paired. Scan the code on the PC again.\"}";
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 401 Unauthorized\r\nContent-Type: application/json\r\n{Cors}Content-Length: {msg.Length}\r\nConnection: close\r\n\r\n{msg}"), ct);
            return;
        }
        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-store\r\nX-Accel-Buffering: no\r\n" + Cors + "Connection: close\r\n\r\nretry: 2000\n\n"), ct);
        string last = ""; long lastSend = 0, lastBeat = Environment.TickCount64;
        while (!ct.IsCancellationRequested)
        {
            long now = Environment.TickCount64; _seen[h] = now;
            string st = WithFlags(_state()).Replace("\r", "").Replace("\n", " ");
            if (st != last && now - lastSend >= 700)
            {
                await stream.WriteAsync(Encoding.UTF8.GetBytes("data: " + st + "\n\n"), ct);
                last = st; lastSend = lastBeat = now;
            }
            else if (now - lastBeat >= 15000) { await stream.WriteAsync(Encoding.ASCII.GetBytes(": ping\n\n"), ct); lastBeat = now; }
            await Task.Delay(250, ct);
        }
    }

    /// <summary>Adds the pairing facts the page needs (controls on or off) to the game's state text.</summary>
    private string WithFlags(string json)
    {
        int i = json.LastIndexOf('}'); if (i < 0) return json;
        return json[..i] + $",\"controls\":{(_s.Controls ? "true" : "false")},\"pc\":{System.Text.Json.JsonSerializer.Serialize(PcName)}" + json[i..];
    }

    private (int, string, string) Pair(string body)
    {
        long now = Environment.TickCount64;
        if (now < _lockUntil) return (403, "application/json", "{\"ok\":false,\"msg\":\"Too many wrong codes. Wait a minute.\"}");
        string code = "";
        try { using var d = System.Text.Json.JsonDocument.Parse(body); code = (d.RootElement.GetProperty("code").GetString() ?? "").Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant(); } catch { }
        if (code == "" || !CodeValid || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(Code)))
        {
            if (++_badTries >= 5) { _lockUntil = now + 60000; _badTries = 0; }
            return (403, "application/json", "{\"ok\":false,\"msg\":\"That code is wrong or has expired. Use the new code on the PC.\"}");
        }
        _badTries = 0;
        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', 'a').Replace('/', 'b').TrimEnd('=');
        _s.Sessions.Add(Hash(token)); _s.Save(); NewCode();
        return (200, "application/json", "{\"ok\":true,\"token\":\"" + token + "\"}");
    }

    public Action? SignedOutAll;
    /// <summary>A phone unpaired itself: its token hash, so alert subscriptions can go too.</summary>
    public Action<string>? Unpaired;
    public void SignOutAll() { _s.Sessions.Clear(); _s.Save(); _seen.Clear(); SignedOutAll?.Invoke(); NewCode(); }
}
