using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace MelvorMods.Core;

/// <summary>
/// Entry point for the native shim. hostfxr loads this assembly in its own isolated context, which would give
/// us a second, uninitialised GodotSharp. So this stub only creates a <see cref="ModLoadContext"/> that shares
/// the game's own context for game assemblies, and runs MelvorMods.Host inside it. Must never throw into the game.
/// </summary>
public static class Bootstrap
{
    private static bool _started;

    [UnmanagedCallersOnly]
    public static int NativeEntry() { Initialize(); return 0; }

    public static void Initialize()
    {
        if (_started) return;
        _started = true;
        var home = Environment.GetEnvironmentVariable("MELVOR_MODS_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "melvor-mods-runtime");
        try
        {
            Directory.CreateDirectory(home);
            var coreDir = Path.GetDirectoryName(typeof(Bootstrap).Assembly.Location)!;
            var game = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "GamesByMalcs.Melvor2");
            var gameAlc = game == null ? null : AssemblyLoadContext.GetLoadContext(game);
            var ctx = new ModLoadContext(Path.Combine(coreDir, "..", "host"), gameAlc);
            var hostAsm = ctx.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(coreDir, "..", "host", "MelvorMods.Host.dll")));
            hostAsm.GetType("MelvorMods.Host.HostMain", throwOnError: true)!
                .GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!
                .Invoke(null, new object?[] { home, ctx });
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(Path.Combine(home, "fatal.log"), $"{DateTime.Now:O} {ex}\n"); } catch { }
        }
    }
}
