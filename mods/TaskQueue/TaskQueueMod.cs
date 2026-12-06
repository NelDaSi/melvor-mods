namespace TaskQueue;

using MelvorMods;

public sealed class TaskQueueMod : IMod
{
    private QueueModel _model = null!;
    private Runner _runner = null!;
    private QueueWindow _window = null!;
    private Dev? _dev;

    public void Initialize(IModContext context)
    {
        _model = new QueueModel(context.DataDirectory);
        _model.Load();
        _runner = new Runner(context, _model);
        _window = new QueueWindow(context, _model, _runner, new SavedQueues(context.DataDirectory, _model));
        _dev = new Dev(context, _model, _runner, _window);
        context.AddWindow("Task Queue", _window.Toggle, Godot.Key.F7, topBarButton: true);
        context.Log.Info($"Task Queue loaded ({_model.Entries.Count} saved entries).");
    }

    public void Shutdown() { _model.Save(); _window.Dispose(); Skills.UnhookKills(); }
}
