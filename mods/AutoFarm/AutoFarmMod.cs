using MelvorMods;

namespace AutoFarm;

public sealed class AutoFarmMod : IMod
{
    private Settings _s = null!;
    private Farmer _farmer = null!;
    private FarmWindow _win = null!;
    private IModContext _ctx = null!;

    public void Initialize(IModContext context)
    {
        _ctx = context;
        _s = Settings.Load(context.DataDirectory, m => context.Log.Warn("auto-farm: " + m));
        _s.Declare(context.Settings);
        _farmer = new Farmer(context, _s);
        _win = new FarmWindow(context, _s, _farmer);
        context.AddWindow("Auto Farm", _win.Toggle, Godot.Key.F8, topBarButton: true);
        context.Frame += OnFrame;
        context.Log.Info($"Auto Farm loaded ({(_s.Enabled ? "on" : "off")}).");
    }

    private int _n;
    private void OnFrame() { _farmer.Frame(); if (++_n % 30 == 0) _win.Refresh(); }

    public void Shutdown() { _win.Dispose(); }   // every settings change is saved at once, so nothing is left to write here
}
