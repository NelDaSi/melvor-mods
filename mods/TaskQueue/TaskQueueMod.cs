namespace TaskQueue;

using MelvorMods;

public sealed class TaskQueueMod : IMod
{
    private QueueModel _model = null!;
    private Runner _runner = null!;
    private QueueWindow _window = null!;
    private Dev? _dev;
    private Pace _pace = null!;
    private PhoneApi? _phone;

    public void Initialize(IModContext context)
    {
        Diag.Init(context.Log);
        _model = new QueueModel(context.DataDirectory);
        _model.Load();
        _pace = new Pace(context.DataDirectory);
        _runner = new Runner(context, _model, _pace);
        _window = new QueueWindow(context, _model, _runner, new SavedQueues(context.DataDirectory, _model));
        _dev = new Dev(context, _model, _runner, _window);
        _phone = new PhoneApi(context, _model, _runner); ModServices.Register<IPhoneBridge>(_phone);
        context.AddWindow("Task Queue", _window.Toggle, Godot.Key.F7, topBarButton: true);
        context.Log.Info($"Task Queue loaded ({_model.Entries.Count} saved entries).");
    }

    public void Shutdown() { _dev?.ResetSpeed(); if (_phone != null) ModServices.Unregister<IPhoneBridge>(_phone); _model.Save(); _pace.Save(); _window.Dispose(); Skills.UnhookKills(); }
}
