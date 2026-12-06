using System.Reflection;
using System.Text.Json;

namespace MelvorMods.Host;

/// <summary>Finds mods under mods/&lt;name&gt;/mod.json, orders by dependencies, loads and initialises each in isolation.</summary>
internal sealed class ModHost
{
    private readonly string _modsDir;
    private readonly FileLog _log;
    private readonly List<(IMod Mod, ModContext Ctx)> _loaded = new();
    private Assembly? _game;
    private readonly WindowRegistry _windows;
    private readonly ModsMenu _menu;

    private readonly System.Runtime.Loader.AssemblyLoadContext _alc;
    public ModHost(string modsDir, FileLog log, System.Runtime.Loader.AssemblyLoadContext alc) {
        _modsDir = modsDir; _log = log; _alc = alc;
        _windows = new WindowRegistry(Paths.Home, log);
        _menu = new ModsMenu(_windows);
        _windows.Add("host", "Mods", _menu.Toggle, Godot.Key.F1);
    }

    public void DiscoverAndLoad()
    {
        Directory.CreateDirectory(_modsDir);
        _game = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "GamesByMalcs.Melvor2");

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

        foreach (var id in Order(found))
        {
            var (m, dir) = found[id];
            LoadOne(m, dir);
        }
        _log.Info($"Loaded {_loaded.Count}/{found.Count} mod(s).");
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
        try
        {
            var asmPath = Path.Combine(dir, m.Assembly);
            var asm = AssemblyLoadContext_LoadFrom(asmPath);
            var type = asm.GetTypes().FirstOrDefault(t => typeof(IMod).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                ?? throw new InvalidOperationException("No IMod implementation found");
            var data = Path.Combine(Paths.Home, "data", m.Id);
            Directory.CreateDirectory(data);
            var ctx = new ModContext(m, dir, data, new FileLog(Path.Combine(Paths.Home, "loader.log"), m.Id), _game, _windows);
            var mod = (IMod)Activator.CreateInstance(type)!;
            mod.Initialize(ctx);
            _loaded.Add((mod, ctx));
            _log.Info($"Loaded mod {m.Id} v{m.Version}");
        }
        catch (Exception ex) { _log.Error($"Failed to load mod '{m.Id}'", ex); }
    }

    private Assembly AssemblyLoadContext_LoadFrom(string path)
    {
        // ModLoadContext lives in Core (a different load context), so call it by reflection.
        _alc.GetType().GetMethod("AddProbeDirectory")?.Invoke(_alc, new object[] { Path.GetDirectoryName(Path.GetFullPath(path))! });
        return _alc.LoadFromAssemblyPath(Path.GetFullPath(path));
    }

    public void RaiseFrame()
    {
        try { _windows.Poll(); _menu.Frame(); } catch (Exception ex) { _log.Error("window/hotkey handling failed", ex); }
        foreach (var (_, ctx) in _loaded) ctx.RaiseFrame();
    }

    public void Shutdown()
    {
        foreach (var (mod, _) in _loaded)
            try { mod.Shutdown(); } catch (Exception ex) { _log.Error("Shutdown failed", ex); }
    }
}

internal sealed class ModContext : IModContext
{
    private readonly WindowRegistry _windows;
    public ModContext(ModManifest m, string dir, string data, IModLog log, Assembly? game, WindowRegistry windows)
    { Manifest = m; ModDirectory = dir; DataDirectory = data; Log = log; GameAssembly = game; _windows = windows; }
    public IModWindow AddWindow(string title, Action toggle, Godot.Key defaultKey = Godot.Key.None) => _windows.Add(Manifest.Id, title, toggle, defaultKey);
    public ModManifest Manifest { get; }
    public string ModDirectory { get; }
    public string DataDirectory { get; }
    public IModLog Log { get; }
    public Assembly? GameAssembly { get; }
    public object? CurrentGame => GameLocator.Current;
    public event Action? Frame;
    internal void RaiseFrame()
    {
        var h = Frame; if (h == null) return;
        foreach (Action a in h.GetInvocationList())
            try { a(); } catch (Exception ex) { Log.Error($"Frame handler threw (mod {Manifest.Id})", ex); }
    }
}
