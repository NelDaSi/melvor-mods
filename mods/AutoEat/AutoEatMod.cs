using Godot;
using MelvorMods;

namespace AutoEat;

/// <summary>Eats combat food when health drops below a limit, whatever you are doing: fighting, thieving or anything else that hurts.</summary>
public sealed class AutoEatMod : IMod
{
    private IModContext _ctx = null!;
    private Eater _eater = null!;
    private EatWindow _win = null!;
    private int _n;

    public void Initialize(IModContext context)
    {
        _ctx = context;
        var s = context.Settings;
        s.Toggle("enabled", "Auto eat", "Eat for you when your health is low. Off until you switch it on.", false);
        s.Number("below", "Eat below", "Eat when your health is under this share of your maximum.", 50, 5, 95, 5, " %");
        s.Toggle("fit", "Don't waste food", "Wait until the food's healing fits in the health you are missing, so you never overheal. Ignored when health is critical (below).", true);
        s.Number("critical", "Critical health", "Under this, eat anyway even if some healing is wasted.", 25, 5, 80, 5, " %");
        s.Toggle("combat", "While fighting", "Eat during combat.", true);
        s.Toggle("thieving", "While thieving", "Eat when thieving hurts you (a failed steal).", true);
        s.Toggle("other", "During other skills", "Eat during any other skill that can hurt you.", true);
        s.Toggle("idle", "While doing nothing", "Eat when no action is running, for example after a fight ends.", false);
        s.Toggle("pick", "Pick food automatically", "When the selected food runs out (or none is selected), select the food in the bank that heals the most.", true);
        s.Number("delay", "Pause between bites", "The shortest wait between two meals, in real seconds.", 0.5, 0.1, 5, 0.1, " s");
        _eater = new Eater(context);
        _win = new EatWindow(context, _eater);
        context.AddWindow("Auto Eat", _win.Toggle, Key.F4, topBarButton: true);
        context.Frame += () => { _eater.Frame(); if (++_n % 30 == 0) { _win.Refresh(); DevTrigger(); } };
        context.Log.Info("Auto Eat loaded.");
    }

    /// <summary>Dev/test: write "status", "set <key> <value>" into ~/melvor-mods-runtime/control/eat.txt; the answer appears in eat-result.txt.</summary>
    private void DevTrigger()
    {
        var f = Path.GetFullPath(Path.Combine(_ctx.DataDirectory, "..", "..", "control", "eat.txt"));
        if (!File.Exists(f)) return;
        string cmd; try { cmd = File.ReadAllText(f).Trim(); File.Delete(f); } catch { return; }
        var p = cmd.Split(' ');
        if (p.Length == 3 && p[0] == "set" && double.TryParse(p[2], System.Globalization.CultureInfo.InvariantCulture, out var v)) _ctx.Settings.SetNumber(p[1], v);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(f)!, "eat-result.txt"), $"{_eater.Status}\neaten={_eater.Eaten}\n{_eater.Last}");
    }

    public void Shutdown() => _win.Dispose();
}
