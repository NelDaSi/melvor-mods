using Godot;

namespace MelvorMods.Host;

/// <summary>Subscribes to the Godot SceneTree's per-frame signal and fans it out to mods.</summary>
internal static class FrameHook
{
    private static ModHost? _host;
    private static FileLog? _log;
    private static bool _loggedFirst;

    public static void Install(ModHost host, FileLog log)
    {
        _host = host; _log = log;
        var ga = typeof(Godot.Engine).Assembly;
        var gc = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(ga);
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name is "GodotSharp" or "GamesByMalcs.Melvor2" or "GodotPlugins"))
            log.Info($"asm {a.GetName().Name} {a.GetName().Version} ctx={System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(a)?.Name} loc={a.Location} dyn={a.IsDynamic}");
        log.Info($"GodotSharp: {ga.Location} ctx={gc?.Name ?? "null"} default={gc == System.Runtime.Loader.AssemblyLoadContext.Default}; copies={AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name == "GodotSharp")}");
        var t = new Thread(() =>
        {
            log.Info("FrameHook thread started");
            Thread.Sleep(int.TryParse(System.Environment.GetEnvironmentVariable("MELVOR_MODS_FRAME_DELAY_MS"), out var d) ? d : 1000);
            for (int i = 0; i < 600; i++)
            {
                try
                {
                    if (i == 0) log.Info("calling Engine.GetMainLoop");
                    var ml = Engine.GetMainLoop();
                    if (i == 0) log.Info("GetMainLoop returned");
                    if (i % 20 == 0) log.Info($"Frame hook attempt {i}: main loop = {(ml == null ? "null" : ml.GetType().FullName)}");
                    if (ml is SceneTree tree)
                    {
                        tree.ProcessFrame += OnFrame;
                        log.Info("Frame hook installed on SceneTree.ProcessFrame");
                        return;
                    }
                }
                catch (Exception ex) { log.Warn($"Frame hook attempt failed: {ex.Message}"); }
                Thread.Sleep(100);
            }
            log.Error("Frame hook: no SceneTree found after 60s");
        }) { IsBackground = true, Name = "MelvorMods.FrameHook" };
        t.Start();
    }

    private static void OnFrame()
    {
        if (!_loggedFirst) { _loggedFirst = true; _log?.Info($"First frame on thread {System.Environment.CurrentManagedThreadId}"); }
        _host?.RaiseFrame();
    }
}
