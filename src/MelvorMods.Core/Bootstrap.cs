using System.Reflection;

namespace MelvorMods.Core;

/// <summary>
/// Entry point called by the injected game patch. Must never throw into the game.
/// Home directory: ~/melvor-mods-runtime (override with MELVOR_MODS_HOME).
/// </summary>
public static class Bootstrap
{
    private static bool _started;

    /// <summary>Native shim entry (hostfxr function pointer, UnmanagedCallersOnly).</summary>
    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    public static int NativeEntry() { Initialize(); return 0; }

    public static void Initialize()
    {
        if (_started) return;
        _started = true;
        try
        {
            var home = Paths.Home;
            Directory.CreateDirectory(home);
            var log = new FileLog(Path.Combine(home, "loader.log"), "core");
            log.Info($"MelvorMods.Core starting. pid={Environment.ProcessId} runtime={Environment.Version}");

            var host = new ModHost(Path.Combine(home, "mods"), log);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => host.Shutdown();
            host.DiscoverAndLoad();
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(Path.Combine(Paths.Home, "fatal.log"), $"{DateTime.Now:O} {ex}\n"); } catch { }
        }
    }
}

internal static class Paths
{
    public static string Home => Environment.GetEnvironmentVariable("MELVOR_MODS_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "melvor-mods-runtime");
}
