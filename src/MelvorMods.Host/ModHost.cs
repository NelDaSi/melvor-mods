using System.Reflection;
using System.Text.Json;

namespace MelvorMods.Host;

/// <summary>One mod on disk, as the Mods window shows it.</summary>
internal sealed record ModInfo(string Id, string Name, string Version, string Description, bool On, bool Loaded, List<string> Dependencies, string Dir);

/// <summary>Finds mods under mods/&lt;name&gt;/mod.json, orders by dependencies, loads and initialises each in its own
/// collectible load context so it can be unloaded and reloaded while the game runs.</summary>
internal sealed class ModHost
{
    private sealed record Loaded(ModManifest Manifest, string Dir, ModAlc Alc, IMod Mod, ModContext Ctx);

    private readonly string _modsDir;
    private readonly FileLog _log;
    private readonly List<Loaded> _loaded = new();
    private Assembly? _game;
    private readonly WindowRegistry _windows;
    private readonly SettingsStore _settings;
    private readonly ModsMenu _menu;
    private readonly TopBar _topBar;
    private readonly ControlChannel _control;
    private readonly Updater _updater;
    private readonly System.Runtime.Loader.AssemblyLoadContext _parent;

    public ModHost(string modsDir, FileLog log, System.Runtime.Loader.AssemblyLoadContext parent)
    {
        _modsDir = modsDir; _log = log; _parent = parent;
        _windows = new WindowRegistry(Paths.Home, log);
        _settings = new SettingsStore(Paths.Home, log);
        _updater = new Updater(Paths.Home, log, ids => Reload(ids), () => LoadedIds, id => _off.Contains(id));
        _menu = new ModsMenu(_windows, _settings, () => Reload((string?)null), () => AllMods(), SetEnabled, id => Reload(id), _updater);
        _windows.Add("host", "Mods", _menu.Toggle, Godot.Key.F1, topBar: true);
        _topBar = new TopBar(_windows, () => _updater.Available);
        _control = new ControlChannel(Path.Combine(Paths.Home, "control"), log, this, _windows, _topBar, _menu, _updater);
    }

    private readonly HashSet<string> _off = new();
    private string DisabledFile => Path.Combine(Paths.Home, "disabled.json");
    private void LoadDisabled()
    {
        _off.Clear();
        try { if (File.Exists(DisabledFile)) foreach (var id in JsonSerializer.Deserialize<List<string>>(File.ReadAllText(DisabledFile)) ?? new()) _off.Add(id); }
        catch (Exception ex) { _log.Error("Could not read disabled.json", ex); }
    }

    /// <summary>Every mod found on disk with its name and whether it is switched on (for the Mods window).</summary>
    public List<ModInfo> AllMods() =>
        Discover().Values.OrderBy(v => v.M.Name, StringComparer.OrdinalIgnoreCase)
            .Select(v => new ModInfo(v.M.Id, string.IsNullOrWhiteSpace(v.M.Name) ? v.M.Id : v.M.Name, v.M.Version, v.M.Description, !_off.Contains(v.M.Id), _loaded.Any(l => l.Manifest.Id == v.M.Id), v.M.Dependencies.ToList(), v.Dir)).ToList();

    /// <summary>Switch a mod off (unload it now and keep it off after restarts) or back on (load it now).</summary>
    public void SetEnabled(string id, bool on)
    {
        if (on) _off.Remove(id); else _off.Add(id);
        try { File.WriteAllText(DisabledFile, JsonSerializer.Serialize(_off.OrderBy(x => x).ToList())); } catch (Exception ex) { _log.Error("Could not save disabled.json", ex); }
        if (on) Reload(new[] { id });
        else { var l = _loaded.FirstOrDefault(x => x.Manifest.Id == id); if (l != null) Unload(l); }
        _log.Info($"Mod {id} switched {(on ? "on" : "off")}");
    }

    public IReadOnlyList<string> LoadedIds => _loaded.Select(l => l.Manifest.Id).ToList();

    private Dictionary<string, (ModManifest M, string Dir)> Discover()
    {
        Directory.CreateDirectory(_modsDir);
        var found = new Dictionary<string, (ModManifest M, string Dir)>();
        foreach (var dir in Directory.GetDirectories(_modsDir))
        {
            var mf = Path.Combine(dir, "mod.json");
            if (!File.Exists(mf)) continue;
            try
            {
                var m = JsonSerializer.Deserialize<ModManifest>(File.ReadAllText(mf), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                if (string.IsNullOrWhiteSpace(m.Id) || string.IsNullOrWhiteSpace(m.Assembly)) throw new InvalidDataException("id and assembly are required");
                found[m.Id] = (m, dir);
            }
            catch (Exception ex) { _log.Error($"Bad manifest {mf}", ex); }
        }
        return found;
    }

    public void DiscoverAndLoad()
    {
        _game = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "GamesByMalcs.Melvor2");
        LoadDisabled();
        var found = Discover();
        foreach (var id in Order(found)) if (!_off.Contains(id)) LoadOne(found[id].M, found[id].Dir);
        _log.Info($"Loaded {_loaded.Count}/{found.Count} mod(s).");
    }

    /// <summary>Unload (all, or the given ids) and load again from disk. Returns a one-line summary.</summary>
    public string Reload(IReadOnlyCollection<string>? only)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var targets = _loaded.Where(l => only == null || only.Count == 0 || only.Contains(l.Manifest.Id)).ToList();
        foreach (var l in targets.AsEnumerable().Reverse()) Unload(l);
        var found = Discover();
        var want = found.Where(kv => !_off.Contains(kv.Key) && (only == null || only.Count == 0 || only.Contains(kv.Key))).ToDictionary(kv => kv.Key, kv => kv.Value);
        foreach (var id in Order(want)) LoadOne(found[id].M, found[id].Dir);
        var msg = $"reloaded {want.Count} mod(s) in {sw.ElapsedMilliseconds} ms; loaded now: {string.Join(", ", LoadedIds)}";
        _log.Info(msg);
        return msg;
    }

    public string Reload(string? only) => Reload(only == null ? null : new[] { only });

    private void Unload(Loaded l)
    {
        try { l.Mod.Shutdown(); } catch (Exception ex) { _log.Error($"Shutdown of '{l.Manifest.Id}' threw", ex); }
        l.Ctx.Dispose();
        _windows.RemoveMod(l.Manifest.Id);
        _settings.Find(l.Manifest.Id)?.ClearDefs();
        _loaded.Remove(l);
        try { l.Alc.Unload(); } catch (Exception ex) { _log.Error("ALC unload failed", ex); }
        _log.Info($"Unloaded mod {l.Manifest.Id}");
    }

    private IEnumerable<string> Order(Dictionary<string, (ModManifest M, string Dir)> found)
    {
        var done = new HashSet<string>(); var visiting = new HashSet<string>(); var result = new List<string>();
        void Visit(string id)
        {
            if (done.Contains(id)) return;
            if (!visiting.Add(id)) { _log.Error($"Dependency cycle at '{id}'"); return; }
            foreach (var d in found[id].M.Dependencies)
            {
                if (found.ContainsKey(d)) Visit(d);
                else _log.Warn($"Mod '{id}' depends on missing mod '{d}'");
            }
            visiting.Remove(id); done.Add(id); result.Add(id);
        }
        foreach (var id in found.Keys.OrderBy(k => k, StringComparer.Ordinal)) Visit(id);
        return result;
    }

    private void LoadOne(ModManifest m, string dir)
    {
        ModAlc? alc = null;
        try
        {
            alc = new ModAlc(m.Id, dir, _parent);
            var asm = alc.LoadMod(Path.Combine(dir, m.Assembly));
            var type = asm.GetTypes().FirstOrDefault(t => typeof(IMod).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                ?? throw new InvalidOperationException("No IMod implementation found");
            var data = Path.Combine(Paths.Home, "data", m.Id);
            Directory.CreateDirectory(data);
            var ctx = new ModContext(m, dir, data, new FileLog(Path.Combine(Paths.Home, "loader.log"), m.Id), _game, _windows, _settings.For(m.Id));
            var mod = (IMod)Activator.CreateInstance(type)!;
            var entry = new Loaded(m, dir, alc, mod, ctx);
            _loaded.Add(entry);
            try { mod.Initialize(ctx); }
            catch { Unload(entry); throw; }
            _log.Info($"Loaded mod {m.Id} v{m.Version}");
        }
        catch (Exception ex) { _log.Error($"Failed to load mod '{m.Id}'", ex); try { alc?.Unload(); } catch { } }
    }

    public void RaiseFrame()
    {
        try { _windows.Poll(); _updater.Frame(); _menu.Frame(); _topBar.Frame(); GameModal.Frame(); _control.Frame(); } catch (Exception ex) { _log.Error("window/hotkey/control handling failed", ex); }
        foreach (var l in _loaded.ToList()) l.Ctx.RaiseFrame();
    }

    public void Shutdown()
    {
        foreach (var l in _loaded)
            try { l.Mod.Shutdown(); } catch (Exception ex) { _log.Error("Shutdown failed", ex); }
    }
}

/// <summary>One collectible context per mod: its own assembly (and private dependencies) are its own; MelvorMods.* and the game come from the parent.</summary>
internal sealed class ModAlc : System.Runtime.Loader.AssemblyLoadContext
{
    private readonly string _dir;
    private readonly System.Runtime.Loader.AssemblyLoadContext _parent;
    public ModAlc(string id, string dir, System.Runtime.Loader.AssemblyLoadContext parent) : base("mod:" + id, isCollectible: true)
    { _dir = dir; _parent = parent; }

    /// <summary>Loaded from a stream so the file on disk is never locked and always read fresh.</summary>
    public Assembly LoadMod(string path) => LoadFromStream(new MemoryStream(File.ReadAllBytes(path)));

    protected override Assembly? Load(AssemblyName name)
    {
        var n = name.Name ?? "";
        if (n == "MelvorMods.Abstractions") return typeof(IMod).Assembly;
        var own = Path.Combine(_dir, n + ".dll");
        if (File.Exists(own) && !n.StartsWith("System.") && !n.StartsWith("Microsoft.")) return LoadFromStream(new MemoryStream(File.ReadAllBytes(own)));
        try { return _parent.LoadFromAssemblyName(name); } catch (FileNotFoundException) { return null; }
    }
}

internal sealed class ModContext : IModContext
{
    private readonly WindowRegistry _windows;
    public ModContext(ModManifest m, string dir, string data, IModLog log, Assembly? game, WindowRegistry windows, ModSettings settings)
    { Settings = settings; Manifest = m; ModDirectory = dir; DataDirectory = data; Log = log; GameAssembly = game; _windows = windows; }
    public IGameStyle GameStyle { get; } = new GameStyleApi();
    public IModSettings Settings { get; }
    public IModWindow AddWindow(string title, Action toggle, Godot.Key defaultKey = Godot.Key.None, bool topBarButton = false) => _windows.Add(Manifest.Id, title, toggle, defaultKey, topBarButton, Manifest.PinTopBar);
    public ModManifest Manifest { get; }
    public string ModDirectory { get; }
    public string DataDirectory { get; }
    public IModLog Log { get; }
    public Assembly? GameAssembly { get; }
    public object? CurrentGame => GameLocator.Current;
    public event Action? Frame;
    private bool _disposed;
    internal void Dispose() { _disposed = true; Frame = null; }
    internal void RaiseFrame()
    {
        var h = Frame; if (h == null || _disposed) return;
        foreach (Action a in h.GetInvocationList())
            try { a(); } catch (Exception ex) { Log.Error($"Frame handler threw (mod {Manifest.Id})", ex); }
    }
}
