using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace MelvorMods.Host;

/// <summary>
/// Looks for a newer release of the loader and mods on GitHub and, when the user asks, installs the new mods without a restart.
///
/// What it does and does not do:
///  - It only runs on an installed release: a package puts core/release.json ({"version","loader"}) in the runtime folder. A development
///    install (scripts/deploy.sh) has no such file, so it is never touched.
///  - Checking is one small request to GitHub's releases API, at most once a day (plus the "Check now" button). Nothing else is sent.
///  - "Update mods now" downloads this system's package from the release, checks it against the release's SHA256SUMS.txt, and swaps the
///    mods/ folders, then hot-reloads them. If a mod fails to load afterwards, the old files are put back.
///  - The loader itself (core/, host/, the native library) is loaded into the game and cannot be swapped while it runs. A release whose
///    loader differs from the installed one is reported as "download the new package" and nothing is changed.
/// </summary>
internal sealed class Updater
{
    public const string Repo = "NelDaSi/melvor-mods";
    private const string DownloadPrefix = "https://github.com/" + Repo + "/releases/download/";
    private const long MaxDownload = 300L * 1024 * 1024;

    public enum Phase { Dev, Idle, Checking, UpToDate, Available, Downloading, Ready, Applying, Done, Error, Reinstall }

    private sealed class StateFile { public bool AutoCheck { get; set; } = true; public long LastCheck { get; set; } public string Skipped { get; set; } = ""; }
    private sealed record Rel(string Tag, string Notes, string Page, Dictionary<string, string> Assets);

    private readonly string _home;
    private readonly FileLog _log;
    private readonly Func<string[], string> _reload;
    private readonly Func<IReadOnlyCollection<string>> _loaded;
    private readonly Func<string, bool> _isOff;
    private readonly object _gate = new();
    private StateFile _state = new();
    private Rel? _rel;
    private string _stagedRoot = "", _stagedLoader = "";
    private bool _autoDone;
    private readonly ulong _startedMs = Godot.Time.GetTicksMsec();

    public Phase State { get; private set; }
    public string Message { get; private set; } = "";
    public string Current { get; private set; } = "";
    public string Latest { get; private set; } = "";
    public string Notes { get; private set; } = "";
    public string Page { get; private set; } = "https://github.com/" + Repo + "/releases";
    /// <summary>Goes up whenever anything the window shows has changed.</summary>
    public int Revision { get; private set; }
    private string _loader = "";

    public bool AutoCheck { get => _state.AutoCheck; set { _state.AutoCheck = value; SaveState(); Bump(); } }
    /// <summary>True while a newer release is known and the user has not skipped it (drives the badge).</summary>
    public bool Available => State == Phase.Available || State == Phase.Reinstall;
    public bool Busy => State is Phase.Checking or Phase.Downloading or Phase.Ready or Phase.Applying;
    public bool CanApply => State == Phase.Available;

    private string ReleaseFile => Path.Combine(_home, "core", "release.json");
    private string StateFilePath => Path.Combine(_home, "update.json");
    private string Staging => Path.Combine(_home, "update-staging");
    private string Backup => Path.Combine(_home, "update-backup");
    /// <summary>Dev/test only: a file with another "latest release" URL (https or file://); the download-address check is skipped then.</summary>
    private string? SourceOverride { get { try { var f = Path.Combine(_home, "update-source.txt"); return File.Exists(f) ? File.ReadAllText(f).Trim() : null; } catch { return null; } } }

    public Updater(string home, FileLog log, Func<string[], string> reload, Func<IReadOnlyCollection<string>> loaded, Func<string, bool> isOff)
    {
        _home = home; _log = log; _reload = reload; _loaded = loaded; _isOff = isOff;
        try { if (File.Exists(StateFilePath)) _state = JsonSerializer.Deserialize<StateFile>(File.ReadAllText(StateFilePath)) ?? new(); } catch { _state = new(); }
        try
        {
            if (File.Exists(ReleaseFile))
            {
                using var d = JsonDocument.Parse(File.ReadAllText(ReleaseFile));
                Current = d.RootElement.GetProperty("version").GetString() ?? "";
                _loader = d.RootElement.TryGetProperty("loader", out var l) ? l.GetString() ?? "" : "";
            }
        }
        catch (Exception ex) { _log.Warn("updater: could not read release.json: " + ex.Message); }
        if (Current == "") { State = Phase.Dev; Message = "This is a development install, so update checks are off."; }
        else { State = Phase.Idle; Message = $"Installed: {Current}."; }
        try { Directory.Delete(Staging, true); } catch { }
    }

    private void Bump() => Revision++;
    private void SaveState() { try { File.WriteAllText(StateFilePath, JsonSerializer.Serialize(_state)); } catch (Exception ex) { _log.Warn("updater: could not save update.json: " + ex.Message); } }
    private void Set(Phase p, string msg) { lock (_gate) { State = p; Message = msg; Bump(); } }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Per-frame, on the main thread: the automatic daily check, and applying a downloaded update.</summary>
    public void Frame()
    {
        if (State == Phase.Ready) { ApplyStaged(); return; }
        if (_autoDone || State != Phase.Idle || !_state.AutoCheck) return;
        if (Godot.Time.GetTicksMsec() - _startedMs < 30_000) return;   // let the game finish starting first
        _autoDone = true;
        if (Now - _state.LastCheck < 24 * 3600) return;
        StartCheck(manual: false);
    }

    public void CheckNow() { if (State != Phase.Dev && !Busy) StartCheck(manual: true); }

    public void Skip()
    {
        if (State is not (Phase.Available or Phase.Reinstall)) return;
        _state.Skipped = Latest; SaveState();
        Set(Phase.UpToDate, $"Skipping {Latest}. You are on {Current}.");
    }

    // ------------------------------------------------------------------ checking
    private void StartCheck(bool manual)
    {
        Set(Phase.Checking, "Checking for updates…");
        Task.Run(async () =>
        {
            try { await CheckAsync(manual); }
            catch (Exception ex)
            {
                _log.Warn("updater: check failed: " + ex.Message);
                if (manual) Set(Phase.Error, "Could not check for updates (are you online?).");
                else Set(Phase.Idle, $"Installed: {Current}.");
            }
        });
    }

    private async Task CheckAsync(bool manual)
    {
        var url = SourceOverride ?? $"https://api.github.com/repos/{Repo}/releases/latest";
        var json = System.Text.Encoding.UTF8.GetString(await Fetch(url, 2_000_000));
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        var tag = r.GetProperty("tag_name").GetString() ?? "";
        var assets = new Dictionary<string, string>();
        if (r.TryGetProperty("assets", out var arr)) foreach (var a in arr.EnumerateArray()) assets[a.GetProperty("name").GetString() ?? ""] = a.GetProperty("browser_download_url").GetString() ?? "";
        var page = r.TryGetProperty("html_url", out var hu) ? hu.GetString() ?? Page : Page;
        if (!page.StartsWith("https://github.com/", StringComparison.Ordinal)) page = "https://github.com/" + Repo + "/releases";
        var rel = new Rel(tag, r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "", page, assets);
        _state.LastCheck = Now;
        if (!TryVersion(tag, out var latest) || !TryVersion(Current, out var cur)) throw new InvalidDataException($"cannot compare versions '{Current}' and '{tag}'");
        lock (_gate)
        {
            _rel = rel; Latest = tag; Notes = rel.Notes; Page = rel.Page;
            if (latest <= cur) { SaveState(); State = Phase.UpToDate; Message = $"You have the latest version ({Current})."; Bump(); return; }
            if (!manual && _state.Skipped == tag) { SaveState(); State = Phase.UpToDate; Message = $"{tag} is available but skipped. You are on {Current}."; Bump(); return; }
            _state.Skipped = ""; SaveState();
            State = Phase.Available; Message = $"Update available: {tag} (you have {Current})."; Bump();
        }
        _log.Info($"updater: {tag} is available (installed {Current})");
    }

    internal static bool TryVersion(string s, out Version v)
    {
        s = (s ?? "").Trim().TrimStart('v', 'V'); int i = s.IndexOfAny(new[] { '-', '+' }); if (i >= 0) s = s[..i];
        return Version.TryParse(s, out v!);
    }

    // ------------------------------------------------------------------ download and check
    public void UpdateNow()
    {
        if (!CanApply || _rel == null) return;
        var rel = _rel;
        Set(Phase.Downloading, $"Downloading {rel.Tag}…");
        Task.Run(() => { try { DownloadAndStage(rel); } catch (Exception ex) { _log.Error("updater: download failed", ex); CleanStaging(); Set(Phase.Error, "The update could not be downloaded: " + ex.Message); } });
    }

    private static string PackagePrefix => OperatingSystem.IsWindows() ? "MelvorMods-Windows" : OperatingSystem.IsMacOS() ? "MelvorMods-macOS" : "MelvorMods-Linux";
    private static string PackageSuffix => OperatingSystem.IsLinux() ? ".tar.gz" : ".zip";

    private void DownloadAndStage(Rel rel)
    {
        var name = rel.Assets.Keys.FirstOrDefault(n => n.StartsWith(PackagePrefix, StringComparison.Ordinal) && n.EndsWith(PackageSuffix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("this release has no package for your system");
        if (!rel.Assets.TryGetValue("SHA256SUMS.txt", out var sumsUrl)) throw new InvalidOperationException("this release has no SHA256SUMS.txt, so the download cannot be checked");
        var sums = System.Text.Encoding.UTF8.GetString(Fetch(sumsUrl, 100_000).GetAwaiter().GetResult());
        var expect = sums.Split('\n').Select(l => l.Trim().Split(new[] { ' ', '*' }, StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length == 2 && p[1] == name).Select(p => p[0]).FirstOrDefault()
            ?? throw new InvalidOperationException("SHA256SUMS.txt does not list " + name);

        CleanStaging(); Directory.CreateDirectory(Staging);
        var archive = Path.Combine(Staging, name);
        var got = Download(rel.Assets[name], archive);
        if (!string.Equals(got, expect, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the download does not match its checksum, so it was thrown away");

        var pkg = Path.Combine(Staging, "pkg"); Directory.CreateDirectory(pkg);
        if (name.EndsWith(".zip", StringComparison.Ordinal)) ZipFile.ExtractToDirectory(archive, pkg);
        else { using var fs = File.OpenRead(archive); using var gz = new GZipStream(fs, CompressionMode.Decompress); TarFile.ExtractToDirectory(gz, pkg, overwriteFiles: true); }
        File.Delete(archive);

        var relFile = Directory.EnumerateFiles(pkg, "release.json", SearchOption.AllDirectories).FirstOrDefault(f => Path.GetFileName(Path.GetDirectoryName(f)) == "core")
            ?? throw new InvalidOperationException("this release is too old to update from inside the game; download its package instead");
        string pkgVer, pkgLoader;
        using (var d = JsonDocument.Parse(File.ReadAllText(relFile)))
        { pkgVer = d.RootElement.GetProperty("version").GetString() ?? ""; pkgLoader = d.RootElement.TryGetProperty("loader", out var l) ? l.GetString() ?? "" : ""; }
        if (pkgVer != rel.Tag) throw new InvalidDataException($"the package says {pkgVer} but the release is {rel.Tag}");
        if (pkgLoader != _loader)
        {
            CleanStaging();
            Set(Phase.Reinstall, $"{rel.Tag} changes the loader itself, which cannot be replaced while the game runs. Download the new package and run its installer.");
            return;
        }
        var root = Path.GetDirectoryName(Path.GetDirectoryName(relFile))!;
        if (!Directory.Exists(Path.Combine(root, "mods"))) throw new InvalidDataException("the package has no mods folder");
        lock (_gate) { _stagedRoot = root; _stagedLoader = pkgLoader; }
        Set(Phase.Ready, "Installing…");   // the main thread picks it up in Frame()
    }

    /// <summary>Downloads to a file, returns its SHA-256 (hex). https from this repo's releases only (unless a test source is set).</summary>
    private string Download(string url, string path)
    {
        if (SourceOverride == null && !url.StartsWith(DownloadPrefix, StringComparison.Ordinal)) throw new InvalidOperationException("refusing to download from " + url);
        using var sha = SHA256.Create();
        using var outFile = File.Create(path);
        using var src = Open(url);
        var buf = new byte[81920]; long total = 0; int n;
        while ((n = src.Read(buf, 0, buf.Length)) > 0)
        {
            total += n; if (total > MaxDownload) throw new InvalidDataException("the download is larger than expected");
            sha.TransformBlock(buf, 0, n, null, 0); outFile.Write(buf, 0, n);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    private static readonly HttpClient Http = MakeClient();
    private static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MelvorMods-Updater");   // GitHub's API requires some user agent; this says nothing about the user
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    private static Stream Open(string url)
    {
        if (url.StartsWith("file://", StringComparison.Ordinal)) return File.OpenRead(new Uri(url).LocalPath);
        if (!url.StartsWith("https://", StringComparison.Ordinal)) throw new InvalidOperationException("only https addresses are allowed");
        var resp = Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        resp.EnsureSuccessStatusCode();
        return resp.Content.ReadAsStream();
    }

    private static Task<byte[]> Fetch(string url, long max)
    {
        using var s = Open(url); using var ms = new MemoryStream();
        var buf = new byte[81920]; int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0) { if (ms.Length + n > max) throw new InvalidDataException("response too large"); ms.Write(buf, 0, n); }
        return Task.FromResult(ms.ToArray());
    }

    private void CleanStaging() { try { if (Directory.Exists(Staging)) Directory.Delete(Staging, true); } catch (Exception ex) { _log.Warn("updater: could not clean staging: " + ex.Message); } }

    // ------------------------------------------------------------------ install (main thread)
    private void ApplyStaged()
    {
        Set(Phase.Applying, "Installing…");
        var modsDir = Path.Combine(_home, "mods"); var from = Path.Combine(_stagedRoot, "mods");
        var moved = new List<(string Name, bool HadOld)>();
        var ids = new List<string>();
        string tag = Latest;
        try
        {
            Directory.CreateDirectory(modsDir);
            try { if (Directory.Exists(Backup)) Directory.Delete(Backup, true); } catch { }
            Directory.CreateDirectory(Backup);
            foreach (var dir in Directory.GetDirectories(from))
            {
                var name = Path.GetFileName(dir); var mf = Path.Combine(dir, "mod.json");
                if (!File.Exists(mf)) continue;
                using var d = JsonDocument.Parse(File.ReadAllText(mf));
                var id = d.RootElement.GetProperty("id").GetString() ?? ""; var asm = d.RootElement.GetProperty("assembly").GetString() ?? "";
                if (id == "" || !File.Exists(Path.Combine(dir, asm))) throw new InvalidDataException($"mod '{name}' in the package is incomplete");
                var dest = Path.Combine(modsDir, name); bool had = Directory.Exists(dest);
                if (had) Directory.Move(dest, Path.Combine(Backup, name));
                moved.Add((name, had));
                Directory.Move(dir, dest);
                ids.Add(id);
            }
            if (ids.Count == 0) throw new InvalidDataException("the package has no mods");
            _reload(ids.ToArray());
            var up = _loaded();
            var failed = ids.Where(id => !_isOff(id) && !up.Contains(id)).ToList();
            if (failed.Count > 0) throw new InvalidOperationException("these mods did not start after the update: " + string.Join(", ", failed));

            WriteRelease(tag, _stagedLoader);
            lock (_gate) { Current = tag; Notes = _rel?.Notes ?? ""; }
            _log.Info($"updater: updated to {tag}: {string.Join(", ", ids)}");
            Set(Phase.Done, $"Updated to {tag}. {ids.Count} mods reloaded; nothing needed a restart.");
        }
        catch (Exception ex)
        {
            _log.Error("updater: update failed, putting the old mods back", ex);
            try
            {
                foreach (var (name, had) in moved)
                {
                    var dest = Path.Combine(modsDir, name);
                    try { if (Directory.Exists(dest)) Directory.Delete(dest, true); } catch { }
                    if (had) Directory.Move(Path.Combine(Backup, name), dest);
                }
                if (ids.Count > 0) _reload(ids.ToArray());
            }
            catch (Exception ex2) { _log.Error("updater: restoring the old mods failed", ex2); }
            Set(Phase.Error, "The update did not work and was undone: " + ex.Message);
        }
        finally { CleanStaging(); }
    }

    private void WriteRelease(string version, string loader)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ReleaseFile)!);
        File.WriteAllText(ReleaseFile, JsonSerializer.Serialize(new { version, loader }) + "\n");
    }
}
