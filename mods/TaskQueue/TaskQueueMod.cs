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
    private Notifier? _notify;
    private Hud? _hud;
    private History _history = null!;

    public void Initialize(IModContext context)
    {
        Diag.Init(context.Log);
        context.Settings.Toggle("resume", "Carry on after a restart", "If the queue was running when the game closed, start it again after the character loads.", true);
        context.Settings.Number("retry", "Retry a keep-stocked step after", "When a keep-stocked step cannot run (for example, missing materials), wait this long before trying it again.", 2, 1, 30, 1, " min");
        context.Settings.Number("toast", "Undo message stays for", "How long the message with the Undo button stays on screen after you change the queue.", 9, 3, 30, 1, " s");
        _model = new QueueModel(context.DataDirectory);
        _model.Load();
        _pace = new Pace(context.DataDirectory);
        _runner = new Runner(context, _model, _pace);
        _history = new History(context.DataDirectory); _runner.History = _history;
        _window = new QueueWindow(context, _model, _runner, new SavedQueues(context.DataDirectory, _model)) { History = _history };
        _notify = new Notifier(context, () => { if (!_window.Visible) _window.Toggle(); }); _runner.Notify = _notify; _phone.Notify = _notify;
        _hud = new Hud(context, _model, _runner, _window);
        _dev = new Dev(context, _model, _runner, _window);
        _phone = new PhoneApi(context, _model, _runner); ModServices.Register<IPhoneBridge>(_phone);
        context.AddWindow("Task Queue", _window.Toggle, Godot.Key.F7, topBarButton: true);
        context.Log.Info($"Task Queue loaded ({_model.Entries.Count} saved entries).");
    }

    public void Shutdown() { _dev?.ResetSpeed(); if (_phone != null) ModServices.Unregister<IPhoneBridge>(_phone); _model.Save(); _pace.Save(); _window.Dispose(); _notify?.Dispose(); _hud?.Dispose(); Skills.UnhookKills(); }
}
