using Godot;
using MelvorMods;

namespace AutoEat;

/// <summary>Eats food when health drops below a limit, whatever you are doing: fighting, thieving or anything else that hurts. Favorite food, a limit per activity, and one piece, up to a target or a full bar.</summary>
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
        s.Choice("pick", "Which food", "Which food to eat. Pick your favorite food in the Auto Eat window (F4). Below the critical health the strongest food is always used.", Eater.Picks, 0,
            new[] { "Your favorite food while you have it; see \"Use other food\" for when it runs out.", "The food that heals the most.", "The strongest food that does not heal more than you are missing, so nothing is wasted.", "The food you have the most of.", "The food you have the least of, to use up leftovers." });
        s.Toggle("fallback", "Use other food when the favorite is out", "When your favorite food runs out, eat the strongest other food instead of stopping.", true);
        s.Choice("amount", "How much to eat", "One piece each time health is low, several pieces until health reaches the target, or as many as fit to fill the health bar.", Eater.Amounts, 0,
            new[] { "Eat one piece, then wait until health is low again.", "Keep eating until health reaches \"Eat until\" below.", "Keep eating until the next piece would be wasted (or the bar is full)." });
        s.Number("target", "Eat until", "For \"Until health is at the target\": keep eating until health reaches this share of the maximum.", 90, 20, 100, 5, " %");
        s.Toggle("fit", "Don't waste food", "Wait until the food's healing fits in the health you are missing, so you never overheal. Ignored when health is critical.", true);
        s.Number("critical", "Critical health", "Under this, eat anyway even if some healing is wasted, and use the strongest food.", 25, 5, 80, 5, " %");
        s.Toggle("combat", "While fighting", "Eat during combat.", true);
        s.Number("below_combat", "Eat below (fighting)", "Eat when health is under this share of the maximum while fighting.", 50, 5, 95, 5, " %");
        s.Toggle("thieving", "While thieving", "Eat when thieving hurts you (a failed steal).", true);
        s.Number("below_thieving", "Eat below (thieving)", "Eat when health is under this share of the maximum while thieving.", 50, 5, 95, 5, " %");
        s.Toggle("other", "During other skills", "Eat during any other skill that can hurt you.", true);
        s.Number("below_other", "Eat below (other skills)", "Eat when health is under this share of the maximum during other skills.", 50, 5, 95, 5, " %");
        s.Toggle("idle", "While doing nothing", "Eat when no action is running, for example after a fight ends.", false);
        s.Number("below_idle", "Eat below (doing nothing)", "Eat when health is under this share of the maximum while nothing is running.", 70, 5, 95, 5, " %");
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
