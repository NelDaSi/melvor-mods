using Godot;
using MelvorMods;

namespace AutoInventory;

/// <summary>
/// Keeps the bank in category tabs (Weapons, Food, Farming, Raw Material, ...). "Tidy now" (F10) sorts the whole bank into fresh tabs;
/// with Auto-file on, anything that lands in the backpack afterwards is filed into its tab by itself.
/// </summary>
public sealed class AutoInventoryMod : IMod
{
    private IModContext _ctx = null!;
    private Organizer _org = null!;
    private InventoryWindow _win = null!;
    private int _n;
    private ulong _lastFile;

    public void Initialize(IModContext context)
    {
        _ctx = context;
        context.Settings.Toggle("auto", "Auto-file new items", "Whenever an item lands in the bank's first tab (the backpack), move it to its category tab. Tabs you made yourself are left alone. Off until you switch it on.", false);
        context.Settings.Toggle("sort", "Sort inside the tabs", "After filing, sort each tab with the bank's own sort option.", true);
        foreach (var c in Classifier.All)
            context.Settings.Toggle("cat." + c.Id, c.Tab, c.Hint + (c.Aliases.Length > 0 ? $" (Reuses a tab you already have called {string.Join(", ", c.Aliases.Take(2).Select(a => "\"" + a + "\""))}.)" : ""), true);
        _org = new Organizer(context, id => context.Settings.GetBool("cat." + id));
        _win = new InventoryWindow(context, _org, () => context.Settings.GetBool("sort"));
        context.AddWindow("Auto Inventory", _win.Toggle, Key.F10, topBarButton: true);
        context.Frame += OnFrame;
        context.Log.Info("Auto Inventory loaded.");
    }

    public void Shutdown() => _win.Dispose();

    /// <summary>Dev/test: write "tidy", "file" or "tabs" into ~/melvor-mods-runtime/control/inv.txt; the answer appears in inv-result.txt.</summary>
    private void DevTrigger()
    {
        var f = Path.GetFullPath(Path.Combine(_ctx.DataDirectory, "..", "..", "control", "inv.txt"));
        if (!File.Exists(f)) return;
        string cmd; try { cmd = File.ReadAllText(f).Trim(); File.Delete(f); } catch { return; }
        string res;
        try
        {
            res = cmd switch
            {
                "tidy" => _org.Tidy(everything: true, sort: _ctx.Settings.GetBool("sort")),
                "file" => _org.FileNew(_ctx.Settings.GetBool("sort")) ?? "nothing to file",
                "tabs" => Tabs(),
                "bank" => OpenBank(),
                _ when cmd.StartsWith("give ") => Give(cmd[5..]),
                _ => "unknown command"
            };
        }
        catch (Exception ex) { res = "ERROR " + ex; }
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(f)!, "inv-result.txt"), res);
    }

    /// <summary>Dev/test: press the game's Bank button in the top bar.</summary>
    private static string OpenBank()
    {
        Node? Find(Node n) { if (n.GetType().Name == "BankNavigationButton") return n; foreach (var c in n.GetChildren()) { var r = Find(c); if (r != null) return r; } return null; }
        var btn = Find(((SceneTree)Engine.GetMainLoop()).Root);
        if (btn == null) return "no Bank button";
        if (btn is BaseButton bb) { bb.EmitSignal(BaseButton.SignalName.Pressed); return "pressed " + btn.Name; }
        return "found " + btn.GetType().BaseType?.Name + " but it is not a button";
    }

    /// <summary>Dev/test: put some of an item into the bank the way the game does when you gather it ("give Raw Cod 3").</summary>
    private string Give(string arg)
    {
        var b = _org.Bank(); if (b == null || _ctx.CurrentGame is not GamesByMalcs.Melvor2.Game g) return "no game";
        int sp = arg.LastIndexOf(' '); var name = arg[..sp]; int qty = int.Parse(arg[(sp + 1)..]);
        var it = g.Data.GetDataRegistryOutput<GamesByMalcs.Melvor2.Data.Items.Item>().GetAllObjects().FirstOrDefault(i => i.DisplayName.ToString() == name);
        if (it == null) return "unknown item";
        b.AddQuantity(it, qty, default);
        return $"added {qty} {name}; it landed in tab {b.InventoryTabs.ToList().FindIndex(t => t.Stacks.Any(x => x.Item == it))}";
    }

    private string Tabs()
    {
        var b = _org.Bank(); if (b == null) return "no bank";
        return string.Join("\n", b.InventoryTabs.Select((t, i) => $"{i} {t.Label} [{t.IconItem?.DisplayName}] ({t.StackCount}): " + string.Join(", ", t.Stacks.Select(x => x.Item.DisplayName.ToString()))));
    }

    private void OnFrame()
    {
        _n++;
        if (_n % 15 == 0) DevTrigger();
        if (_n % 20 == 0) _win.Refresh();
        if (_n % 45 != 0 || !_ctx.Settings.GetBool("auto")) return;
        if (Time.GetTicksMsec() - _lastFile < 1500) return;
        try { var r = _org.FileNew(_ctx.Settings.GetBool("sort")); if (r != null) { _lastFile = Time.GetTicksMsec(); _win.Report(r); } }
        catch (Exception ex) { _ctx.Log.Error("auto-inventory: filing failed", ex); _lastFile = Time.GetTicksMsec() + 20_000; }
    }
}
