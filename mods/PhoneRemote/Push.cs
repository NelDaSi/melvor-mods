using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PhoneRemote;

/// <summary>Web Push (RFC 8030 / 8291 / 8292) without outside libraries: the computer signs with its own VAPID key, encrypts the message for one phone and posts it to the push service (Apple, Google, Mozilla) that wakes the phone's app.</summary>
internal sealed class WebPush
{
    /// <summary>Who we say we are to the push service. A web address is allowed here; no personal contact details are sent.</summary>
    private const string Subject = "https://github.com/NelDaSi/melvor-mods";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly ECDsa _vapid; private readonly string _dir;
    private readonly object _keyLock = new(); private readonly Dictionary<string, ECDsa> _extra = new();   // keys adopted from the phone's home computer: public key -> key
    public string PublicKey { get; }   // this computer's own key, base64url uncompressed point: what the page passes to pushManager.subscribe

    public WebPush(string dataDir)
    {
        _dir = dataDir; string file = Path.Combine(dataDir, "vapid.json");
        _vapid = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            if (File.Exists(file))
            {
                using var d = JsonDocument.Parse(File.ReadAllText(file));
                _vapid.ImportPkcs8PrivateKey(Convert.FromBase64String(d.RootElement.GetProperty("private").GetString()!), out _);
            }
            else throw new FileNotFoundException();
        }
        catch
        {
            _vapid.Dispose(); _vapid = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(file, JsonSerializer.Serialize(new Dictionary<string, string> { ["private"] = Convert.ToBase64String(_vapid.ExportPkcs8PrivateKey()) }));
            if (!OperatingSystem.IsWindows()) try { File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
        }
        PublicKey = PublicOf(_vapid);
        try
        {   // keys of other computers this phone is paired with: a phone's alert subscription is tied to one key, so all its computers sign with the same one
            string ef = Path.Combine(_dir, "vapid-extra.json");
            if (File.Exists(ef)) foreach (var k in JsonSerializer.Deserialize<List<string>>(File.ReadAllText(ef)) ?? new()) { var e = ECDsa.Create(); e.ImportPkcs8PrivateKey(Convert.FromBase64String(k), out _); _extra[PublicOf(e)] = e; }
        }
        catch { }
    }

    private static string PublicOf(ECDsa k) { var p = k.ExportParameters(false); return B64(Concat(new byte[] { 4 }, p.Q.X!, p.Q.Y!)); }

    /// <summary>This computer's own private key (PKCS#8, base64), to hand to the phone so its other computers can sign alerts for the same subscription.</summary>
    public string ExportOwnPrivate() => Convert.ToBase64String(_vapid.ExportPkcs8PrivateKey());

    /// <summary>Use another computer's key too. Returns its public key.</summary>
    public string Adopt(string pkcs8Base64)
    {
        var e = ECDsa.Create(); e.ImportPkcs8PrivateKey(Convert.FromBase64String(pkcs8Base64), out _);
        if (e.KeySize != 256) { e.Dispose(); throw new CryptographicException("not a P-256 key"); }
        string pub = PublicOf(e);
        lock (_keyLock)
        {
            if (pub == PublicKey || _extra.ContainsKey(pub)) { e.Dispose(); return pub; }
            _extra[pub] = e;
            File.WriteAllText(Path.Combine(_dir, "vapid-extra.json"), JsonSerializer.Serialize(_extra.Values.Select(x => Convert.ToBase64String(x.ExportPkcs8PrivateKey())).ToList()));
            if (!OperatingSystem.IsWindows()) try { File.SetUnixFileMode(Path.Combine(_dir, "vapid-extra.json"), UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
        }
        return pub;
    }

    /// <summary>Do we hold this key (our own or an adopted one)?</summary>
    public bool Knows(string pub) { lock (_keyLock) return pub == PublicKey || _extra.ContainsKey(pub); }
    private ECDsa KeyFor(string? pub) { if (string.IsNullOrEmpty(pub) || pub == PublicKey) return _vapid; lock (_keyLock) return _extra.TryGetValue(pub, out var k) ? k : _vapid; }

    /// <summary>Development only: with a file named allow-test-push in the data folder, an http address on this very computer may stand in for the push service, so delivery can be tested without a phone.</summary>
    public bool TestEndpointAllowed(Uri u) => u.IsLoopback && File.Exists(Path.Combine(_dir, "allow-test-push"));

    public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] FromB64(string s) { s = s.Replace('-', '+').Replace('_', '/'); s = s.PadRight((s.Length + 3) / 4 * 4, '='); return Convert.FromBase64String(s); }
    private static byte[] Concat(params byte[][] a) { var r = new byte[a.Sum(x => x.Length)]; int o = 0; foreach (var x in a) { Buffer.BlockCopy(x, 0, r, o, x.Length); o += x.Length; } return r; }

    /// <summary>"vapid t=…, k=…" for a push service at this endpoint (RFC 8292).</summary>
    public string Authorization(string endpoint, DateTimeOffset? now = null, string? vapidPub = null)
    {
        var key = KeyFor(vapidPub); string pubUsed = key == _vapid ? PublicKey : vapidPub!;
        var uri = new Uri(endpoint);
        string header = B64(Encoding.UTF8.GetBytes("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"));
        long exp = (now ?? DateTimeOffset.UtcNow).AddHours(12).ToUnixTimeSeconds();
        string claims = B64(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { aud = uri.GetLeftPart(UriPartial.Authority), exp, sub = Subject })));
        var sig = key.SignData(Encoding.ASCII.GetBytes(header + "." + claims), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"vapid t={header}.{claims}.{B64(sig)}, k={pubUsed}";
    }

    /// <summary>Encrypt a message for one phone (RFC 8291, aes128gcm). The last three arguments exist so the official test vector can be reproduced.</summary>
    public static byte[] Encrypt(byte[] plaintext, byte[] uaPublic, byte[] authSecret, ECDiffieHellman? ephemeral = null, byte[]? salt = null)
    {
        using var eph = ephemeral ?? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var ep = eph.ExportParameters(false); var asPublic = Concat(new byte[] { 4 }, ep.Q.X!, ep.Q.Y!);
        using var ua = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = uaPublic[1..33], Y = uaPublic[33..65] } });
        byte[] secret = eph.DeriveRawSecretAgreement(ua.PublicKey);
        byte[] prkKey = HKDF.Extract(HashAlgorithmName.SHA256, secret, authSecret);
        byte[] ikm = HKDF.Expand(HashAlgorithmName.SHA256, prkKey, 32, Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), uaPublic, asPublic));
        salt ??= RandomNumberGenerator.GetBytes(16);
        byte[] prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        byte[] cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        byte[] nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));
        var record = Concat(plaintext, new byte[] { 2 });   // 2 = last record
        var cipher = new byte[record.Length]; var tag = new byte[16];
        using (var gcm = new AesGcm(cek, 16)) gcm.Encrypt(nonce, record, cipher, tag);
        return Concat(salt, new byte[] { 0, 0, 0x10, 0 }, new byte[] { 65 }, asPublic, cipher, tag);   // record size 4096
    }

    /// <summary>Send one notification. Returns null when delivered, "gone" when the phone's subscription no longer exists, or an error text.</summary>
    public async Task<string?> Send(string endpoint, string p256dh, string auth, string json, string urgency = "normal", string? vapidPub = null)
    {
        try
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var u) || (u.Scheme != "https" && !TestEndpointAllowed(u))) return "bad endpoint";
            var body = Encrypt(Encoding.UTF8.GetBytes(json), FromB64(p256dh), FromB64(auth));
            using var req = new HttpRequestMessage(HttpMethod.Post, u) { Content = new ByteArrayContent(body) };
            req.Content.Headers.ContentType = new("application/octet-stream"); req.Content.Headers.ContentEncoding.Add("aes128gcm");
            req.Headers.TryAddWithoutValidation("Authorization", Authorization(endpoint, null, vapidPub));
            req.Headers.TryAddWithoutValidation("TTL", "3600"); req.Headers.TryAddWithoutValidation("Urgency", urgency);
            using var res = await Http.SendAsync(req);
            int c = (int)res.StatusCode;
            if (c is >= 200 and < 300) return null;
            if (c is 404 or 410) return "gone";
            return $"push service answered {c}";
        }
        catch (Exception ex) { return ex.Message; }
    }
}
