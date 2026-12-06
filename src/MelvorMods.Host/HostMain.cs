using System.Runtime.Loader;

namespace MelvorMods.Host;

public static class HostMain
{
    /// <summary>Called by MelvorMods.Core.Bootstrap via reflection (so Core needs no reference to Host).</summary>
    public static void Run(string home, AssemblyLoadContext loadContext)
    {
        Paths.Home = home;
        var log = new FileLog(Path.Combine(home, "loader.log"), "core");
        log.Info($"MelvorMods.Host starting. pid={Environment.ProcessId} runtime={Environment.Version}");
        var host = new ModHost(Path.Combine(home, "mods"), log, loadContext);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => host.Shutdown();
        host.DiscoverAndLoad();
        FrameHook.Install(host, log);
    }
}

internal static class Paths
{
    public static string Home { get; set; } = "";
}
