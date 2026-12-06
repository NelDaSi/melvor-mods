using System.Reflection;

namespace MelvorModLoader.Compat;

/// <summary>MelvorMods module that hosts mods written for the Nexus loader (compat-mods/&lt;Name&gt;/&lt;Name&gt;.dll).</summary>
public sealed class CompatMod : MelvorMods.IMod
{
    private MelvorMods.IModContext _host = null!;
    private WindowRegistry _windows = null!;
    private readonly List<ModContext> _ctxs = new();

    public void Initialize(MelvorMods.IModContext context)
    {
        _host = context;
        _windows = new WindowRegistry(context.Log.Info);
        var root = Path.Combine(Path.GetDirectoryName(context.DataDirectory)!, "..", "compat-mods");
        root = Path.GetFullPath(root);
        Directory.CreateDirectory(root);
        context.Frame += OnFrame;
        foreach (var dir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
            LoadFolder(dir);
    }

    private void LoadFolder(string dir)
    {
        var name = Path.GetFileName(dir);
        foreach (var dll in Directory.GetFiles(dir, "*.dll"))
        {
            if (Path.GetFileName(dll).Equals("MelvorModLoader.dll", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var alc = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(typeof(CompatMod).Assembly)!;
                alc.GetType().GetMethod("AddProbeDirectory")?.Invoke(alc, new object[] { dir });
                var asm = alc.LoadFromAssemblyPath(dll);
                foreach (var t in asm.GetTypes().Where(t => typeof(IMod).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface))
                {
                    var ctx = new ModContext(name, dir, _host.Log.Info, _windows);
                    _ctxs.Add(ctx);
                    ((IMod)Activator.CreateInstance(t)!).OnLoad(ctx);
                    _host.Log.Info($"[compat] loaded {name} ({t.FullName})");
                }
            }
            catch (Exception ex) { _host.Log.Error($"[compat] failed to load {dll}", ex); }
        }
    }

    private void OnFrame()
    {
        try { _windows.Poll(); } catch (Exception ex) { _host.Log.Error("[compat] hotkey poll failed", ex); }
        foreach (var c in _ctxs)
            try { c.RaiseFrame(); } catch (Exception ex) { _host.Log.Error($"[compat] frame handler threw in {c.Name}", ex); }
    }
}
