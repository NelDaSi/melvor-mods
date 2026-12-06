using System.Reflection;
using System.Runtime.Loader;

namespace MelvorMods.Core;

/// <summary>
/// Load context for the host and all mods. MelvorMods.* assemblies come from our own folders; everything
/// else (notably GodotSharp, whose static native bindings are only initialised in the game's context) is
/// taken from the game's context so type identity and native state are shared.
/// </summary>
public sealed class ModLoadContext : AssemblyLoadContext
{
    private readonly string _hostDir;
    private readonly AssemblyLoadContext? _game;
    private readonly List<string> _extraDirs = new();

    public ModLoadContext(string hostDir, AssemblyLoadContext? game) : base("MelvorMods", isCollectible: false)
    { _hostDir = Path.GetFullPath(hostDir); _game = game; }

    public void AddProbeDirectory(string dir) => _extraDirs.Add(Path.GetFullPath(dir));

    protected override Assembly? Load(AssemblyName name)
    {
        var n = name.Name ?? "";
        if (n.StartsWith("System.") || n.StartsWith("Microsoft.") || n is "System" or "mscorlib" or "netstandard") return null; // framework: default
        if (n.StartsWith("MelvorMods."))
            foreach (var dir in _extraDirs.Prepend(_hostDir))
            {
                var p = Path.Combine(dir, n + ".dll");
                if (File.Exists(p)) return LoadFromAssemblyPath(p);
            }
        if (_game != null)
            try { return _game.LoadFromAssemblyName(name); } catch (FileNotFoundException) { }
        foreach (var dir in _extraDirs)
        {
            var p = Path.Combine(dir, n + ".dll");
            if (File.Exists(p)) return LoadFromAssemblyPath(p);
        }
        return null;
    }
}
