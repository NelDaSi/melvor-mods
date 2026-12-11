using System.Text.Json;
using MelvorMods;

namespace PhoneRemote;

/// <summary>The phones that asked for alerts, and the rules that decide when one is sent. Alerts go out only while no phone has the page open (an open page shows its own banner).</summary>
internal sealed class Alerts
{
    private sealed class Sub { public string Vapid { get; set; } = ""; public string Endpoint { get; set; } = ""; public string P256dh { get; set; } = ""; public string Auth { get; set; } = ""; public string Token { get; set; } = ""; public DateTime Created { get; set; } = DateTime.Now; }

    private readonly string _file; private readonly Settings _s; private readonly WebPush _push; private readonly IModContext _ctx;
    private readonly object _lock = new(); private List<Sub> _subs = new();
    public Alerts(IModContext ctx, Settings s, WebPush push) { _ctx = ctx; _s = s; _push = push; _file = Path.Combine(ctx.DataDirectory, "push.json"); try { if (File.Exists(_file)) _subs = JsonSerializer.Deserialize<List<Sub>>(File.ReadAllText(_file)) ?? new(); } catch { } }
    private void Save() { try { File.WriteAllText(_file, JsonSerializer.Serialize(_subs)); } catch { } }
    public int Count { get { lock (_lock) return _subs.Count(x => _s.Sessions.Contains(x.Token)); } }
    public void Remove(string token) { lock (_lock) { _subs.RemoveAll(x => x.Token == token); Save(); } }
    public void Clear() { lock (_lock) { _subs.Clear(); Save(); } }

    public static void Declare(IModSettings o)
    {
        o.Toggle("alert_events", "Alert: queue events", "Queue finished, a step failed, a safety rule paused the queue.", true);
        o.Toggle("alert_hp", "Alert: low HP in a fight", "HP under 35% while fighting.", true);
        o.Toggle("alert_food", "Alert: low on food", "Out of combat food, or under 10 left, while fighting.", true);
        o.Toggle("alert_bank", "Alert: bank almost full", "Fewer than 5 free bank slots.", true);
        o.Toggle("alert_farm", "Alert: farm ready", "Crops are ready to harvest.", false);
        o.Toggle("alert_idle", "Alert: nothing is running", "The character has done nothing for the number of minutes below.", false);
        o.Number("alert_idle_min", "Idle alert after", "How long nothing must run before the idle alert.", 5, 1, 120, 1, " min");
    }

    // ---- the phone page's requests (all authenticated): /api/push/key, /subscribe, /unsubscribe, /test
    public async Task<(int, string)?> Handle(string path, string body, string token)
    {
        string Ok(object o) => JsonSerializer.Serialize(o);
        switch (path)
        {
            case "/api/push/key":
                lock (_lock) return (200, Ok(new { ok = true, key = _push.PublicKey, subscribed = _subs.Any(x => x.Token == token) }));
            case "/api/push/vapid":
                // the phone's home computer hands its push key to the phone, which passes it to the phone's other computers (so one subscription works for all)
                return (200, Ok(new { ok = true, key = _push.PublicKey, @private = _push.ExportOwnPrivate() }));
            case "/api/push/adopt":
                try
                {
                    using var d = JsonDocument.Parse(body); string pub = _push.Adopt(d.RootElement.GetProperty("private").GetString() ?? "");
                    return (200, Ok(new { ok = true, key = pub }));
                }
                catch { return (400, Ok(new { ok = false, msg = "That key is not valid." })); }
            case "/api/push/subscribe":
                try
                {
                    using var d = JsonDocument.Parse(body); var r = d.RootElement;
                    string ep = r.GetProperty("endpoint").GetString() ?? "", p = r.GetProperty("keys").GetProperty("p256dh").GetString() ?? "", a = r.GetProperty("keys").GetProperty("auth").GetString() ?? "";
                    string vk = r.TryGetProperty("vapid", out var vv) ? vv.GetString() ?? "" : "";
                    if (vk != "" && !_push.Knows(vk)) return (400, Ok(new { ok = false, msg = "This computer does not have the phone's alert key yet.", need = "adopt" }));
                    if (!Uri.TryCreate(ep, UriKind.Absolute, out var u) || (u.Scheme != "https" && !_push.TestEndpointAllowed(u)) || WebPush.FromB64(p).Length != 65 || WebPush.FromB64(a).Length < 16) return (400, Ok(new { ok = false, msg = "That subscription is not valid." }));
                    lock (_lock)
                    {
                        _subs.RemoveAll(x => x.Endpoint == ep || x.Token == token);
                        if (_subs.Count >= 20) _subs.RemoveAt(0);
                        _subs.Add(new Sub { Endpoint = ep, P256dh = p, Auth = a, Token = token, Vapid = vk }); Save();
                    }
                    return (200, Ok(new { ok = true, msg = "Alerts are on for this phone." }));
                }
                catch { return (400, Ok(new { ok = false, msg = "That subscription is not valid." })); }
            case "/api/push/unsubscribe":
                lock (_lock) { _subs.RemoveAll(x => x.Token == token); Save(); }
                return (200, Ok(new { ok = true, msg = "Alerts are off for this phone." }));
            case "/api/push/test":
                {
                    List<Sub> mine; lock (_lock) mine = _subs.Where(x => x.Token == token).ToList();
                    if (mine.Count == 0) return (200, Ok(new { ok = false, msg = "Turn alerts on first." }));
                    string? err = null;
                    foreach (var s in mine) err = await SendOne(s, "Melvor Remote", "This is a test alert. Alerts work.", "test", "normal") ?? err;
                    return (200, Ok(new { ok = err == null, msg = err == null ? "Test alert sent." : "Could not send: " + err }));
                }
        }
        return null;
    }

    private async Task<string?> SendOne(Sub s, string title, string text, string tag, string urgency)
    {
        string? err = await _push.Send(s.Endpoint, s.P256dh, s.Auth, JsonSerializer.Serialize(new { title = PcName == "" ? title : title + " · " + PcName, body = text, tag, url = "/" }), urgency, s.Vapid);
        if (err == "gone") { lock (_lock) { _subs.Remove(s); Save(); } return null; }
        if (err != null) _ctx.Log.Info("alert not delivered: " + err);
        return err;
    }

    /// <summary>Send to every signed-in phone, off the game's thread.</summary>
    private void Broadcast(string title, string text, string tag, string urgency)
    {
        List<Sub> all; lock (_lock) all = _subs.Where(x => _s.Sessions.Contains(x.Token)).ToList();
        if (all.Count == 0) return;
        _ = Task.Run(async () => { foreach (var s in all) await SendOne(s, title, text, tag, urgency); });
    }

    // ---- rules
    private long _lastEvent = -1; private bool _hpLow, _foodLow, _bankLow; private int _farmSeen; private long _idleSince; private bool _idleSent;
    public int Fired { get; private set; }
    /// <summary>Added to every alert title so alerts from several computers can be told apart.</summary>
    public string PcName { get; set; } = "";

    /// <summary>Look at a fresh state snapshot. Each rule fires once when its condition starts, and again only after it has cleared. <paramref name="phoneOpen"/>: a phone has the page open, so only the bookkeeping runs.</summary>
    public void Evaluate(string stateJson, bool phoneOpen, long nowMs)
    {
        try
        {
            using var d = JsonDocument.Parse(stateJson); var r = d.RootElement;
            if (!r.TryGetProperty("ready", out var rd) || !rd.GetBoolean()) return;
            var o = _ctx.Settings;
            void Fire(string key, string title, string text, string tag, string urgency = "normal") { if (phoneOpen || !o.GetBool(key)) return; Fired++; Broadcast(title, text, tag, urgency); }

            // queue events: never replay what happened before the server started
            if (r.TryGetProperty("events", out var evs) && evs.ValueKind == JsonValueKind.Array)
            {
                long max = _lastEvent;
                foreach (var e in evs.EnumerateArray())
                {
                    long id = e.GetProperty("id").GetInt64(); max = Math.Max(max, id);
                    if (_lastEvent >= 0 && id > _lastEvent) Fire("alert_events", e.GetProperty("title").GetString() ?? "Task Queue", e.GetProperty("text").GetString() ?? "", "event-" + id, e.TryGetProperty("bad", out var b) && b.GetBoolean() ? "high" : "normal");
                }
                _lastEvent = Math.Max(max, 0);
            }
            var pl = r.GetProperty("player"); bool fighting = pl.TryGetProperty("fighting", out var f) && f.GetBoolean();
            double hp = pl.TryGetProperty("hp", out var h) && h.ValueKind == JsonValueKind.Number ? h.GetDouble() : 100;
            int food = pl.TryGetProperty("food", out var fo) && fo.ValueKind == JsonValueKind.Number ? fo.GetInt32() : -1;
            int free = pl.TryGetProperty("bankFree", out var bf) && bf.ValueKind == JsonValueKind.Number ? bf.GetInt32() : 99;

            bool hpLow = fighting && hp < 35; if (hpLow && !_hpLow) Fire("alert_hp", "HP is low", $"Your HP is at {hp:0}%.", "hp", "high"); if (!hpLow && (!fighting || hp > 50)) _hpLow = false; else if (hpLow) _hpLow = true;
            bool foodLow = fighting && food >= 0 && food < 10; if (foodLow && !_foodLow) Fire("alert_food", food == 0 ? "Out of food" : "Low on food", food == 0 ? "No combat food left." : $"Only {food} food left.", "food", "high"); if (!foodLow && (!fighting || food >= 10)) _foodLow = false; else if (foodLow) _foodLow = true;
            bool bankLow = free < 5; if (bankLow && !_bankLow) Fire("alert_bank", "Bank almost full", $"Only {free} free bank slots.", "bank"); if (free >= 10) _bankLow = false; else if (bankLow) _bankLow = true;
            int farm = r.TryGetProperty("farmReady", out var fr) && fr.ValueKind == JsonValueKind.Number ? fr.GetInt32() : -1;
            if (farm > 0 && farm > _farmSeen) Fire("alert_farm", "Farm ready", $"{farm} plot{(farm == 1 ? "" : "s")} can be harvested.", "farm"); _farmSeen = Math.Max(farm, 0);

            bool idle = (!r.TryGetProperty("running", out var run) || run.ValueKind == JsonValueKind.Null) && r.TryGetProperty("runner", out var rn) && rn.GetProperty("state").GetString() == "Idle";
            if (!idle) { _idleSince = 0; _idleSent = false; }
            else
            {
                if (_idleSince == 0) _idleSince = nowMs;
                if (!_idleSent && nowMs - _idleSince >= (long)(o.GetNumber("alert_idle_min") * 60000)) { _idleSent = true; Fire("alert_idle", "Nothing is running", "Your character has been idle for a while.", "idle"); }
            }
        }
        catch (Exception ex) { _ctx.Log.Error("alert rules failed", ex); }
    }
}
