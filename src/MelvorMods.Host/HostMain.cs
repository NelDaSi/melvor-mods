using System.Runtime.Loader;

namespace MelvorMods.Host;

public static class HostMain
{
    /// <summary>Copies deploy.sh's source stamp (hash of the loader sources it deployed) to loaded.txt: what this process is running, so deploy.sh can tell if a restart is really needed.</summary>
    private static void WriteLoadedManifest(string home, string path, FileLog log)
    {
        try
        {
            var stamp = Path.Combine(home, "deployed.stamp");
            File.WriteAllText(path, File.Exists(stamp) ? File.ReadAllText(stamp) : "unknown\n");
        }
        catch (Exception ex) { log.Warn("could not write loaded.txt: " + ex.Message); }
    }

    /// <summary>Called by MelvorMods.Core.Bootstrap via reflection (so Core needs no reference to Host).</summary>
    public static void Run(string home, AssemblyLoadContext loadContext)
    {
        Paths.Home = home;
        var log = new FileLog(Path.Combine(home, "loader.log"), "core");
        log.Info($"MelvorMods.Host starting. pid={Environment.ProcessId} runtime={Environment.Version}");
        var host = new ModHost(Path.Combine(home, "mods"), log, loadContext);
        var loaded = Path.Combine(home, "loaded.txt");
        WriteLoadedManifest(home, loaded, log);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { host.Shutdown(); try { File.Delete(loaded); } catch { } };
        host.DiscoverAndLoad();
        FrameHook.Install(host, log);
    }
}

internal static class Paths
{
    public static string Home { get; set; } = "";
}
