namespace TaskQueue;

using MelvorMods;

/// <summary>Placeholder: proves the loader runs a module. Real queue/rules engine comes next.</summary>
public sealed class TaskQueueMod : IMod
{
    public void Initialize(IModContext context)
    {
        context.Log.Info($"Task Queue loaded. game assembly: {(context.GameAssembly?.GetName().Version?.ToString() ?? "not yet loaded")}");
        int n = 0; context.Frame += () => { if (++n % 600 == 0) context.Log.Info($"frame heartbeat {n}"); };
    }
}
