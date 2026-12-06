namespace TaskQueue;

using MelvorMods;

public sealed class TaskQueueMod : IMod
{
    private IModContext _ctx = null!;

    public void Initialize(IModContext context)
    {
        _ctx = context;
        context.Log.Info("Task Queue loaded.");
        context.AddWindow("Task Queue", Toggle, Godot.Key.F7);
    }

    private void Toggle() => _ctx.Log.Info("Task Queue window toggled (placeholder)");
}
