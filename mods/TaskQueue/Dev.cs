using GamesByMalcs.Melvor2;
using MelvorMods;

namespace TaskQueue;

/// <summary>
/// Dev/test driver: write commands to ~/melvor-mods-runtime/control/tq.txt, read control/tq-result.txt.
///   add Skill|Target name|RuleType|Value|WhenType|WhenValue|item search text
///   clear | start | pause | state | targets Skill | items text | ui-search text
/// </summary>
internal sealed class Dev
{
    private readonly IModContext _ctx;
    private readonly QueueModel _model;
    private readonly Runner _runner;
    private readonly QueueWindow _window;
    private readonly string _cmd, _res;
    private int _frames;
    private ulong _scaleUntilMs;   // real-time deadline after which the game speed goes back to normal

    public Dev(IModContext ctx, QueueModel model, Runner runner, QueueWindow window)
    {
        _ctx = ctx; _model = model; _runner = runner; _window = window;
        var dir = Path.GetFullPath(Path.Combine(ctx.DataDirectory, "..", "..", "control"));
        _cmd = Path.Combine(dir, "tq.txt"); _res = Path.Combine(dir, "tq-result.txt");
        ctx.Frame += OnFrame;
    }

    /// <summary>Put the game speed back to normal (also used when the mod unloads).</summary>
    public void ResetSpeed() { if (_scaleUntilMs != 0) { SetSpeed(1); _scaleUntilMs = 0; } }

    /// <summary>The game counts physics ticks and ignores Godot's TimeScale, so speeding it up means running more physics ticks per second.</summary>
    private static void SetSpeed(int k) { Godot.Engine.MaxPhysicsStepsPerFrame = Math.Max(8, 2 * k + 2); Godot.Engine.PhysicsTicksPerSecond = 60 * k; }

    private void OnFrame()
    {
        if (_scaleUntilMs != 0 && Godot.Time.GetTicksMsec() >= _scaleUntilMs) { SetSpeed(1); _scaleUntilMs = 0; _ctx.Log.Info("dev: game speed back to normal"); }
        if (++_frames % 15 != 0 || !File.Exists(_cmd)) return;
        string[] lines;
        try { lines = File.ReadAllLines(_cmd); File.Delete(_cmd); } catch { return; }
        var o = new List<string>();
        foreach (var l in lines.Select(x => x.Trim()).Where(x => x != ""))
        {
            o.Add("> " + l);
            try { o.Add(Run(l)); } catch (Exception ex) { o.Add("ERROR " + ex.Message); }
        }
        o.Add("done");
        File.WriteAllLines(_res, o);
    }

    private string Run(string line)
    {
        var sp = line.Split(' ', 2); var arg = sp.Length > 1 ? sp[1] : "";
        var g = _ctx.CurrentGame as Game;
        switch (sp[0])
        {
            case "timescale":   // timescale <factor 1-16> [real seconds, default 60, max 300]: speeds the whole game up for testing, then resets itself
                {
                    var a = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (a.Length == 0 || !double.TryParse(a[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f)) return "usage: timescale <1-16> [seconds]";
                    f = Math.Round(Math.Clamp(f, 1, 16)); int secs = a.Length > 1 && int.TryParse(a[1], out var sc) ? Math.Clamp(sc, 1, 300) : 60;
                    if (f <= 1) { SetSpeed(1); _scaleUntilMs = 0; return "game speed normal"; }
                    SetSpeed((int)f); _scaleUntilMs = Godot.Time.GetTicksMsec() + (ulong)secs * 1000;
                    _ctx.Log.Info($"dev: game speed x{f} for {secs}s");
                    return $"game speed x{f} for {secs}s, then back to normal";
                }
            case "farmgrow":   // finish the growth timer of every growing plot at once (for testing Auto Farm)
                {
                    var fc = g!.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Farming.FarmingEntity>().FirstOrDefault()?.Passive;
                    if (fc == null) return "no farming";
                    int n = 0;
                    foreach (var p in fc.ActivePlots.Values) { var t = p.IsPurchased && !p.CanHarvest ? p.State.Timer : null; if (t != null && t.IsRunning) { t.GetType().GetMethod("Fire", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!.Invoke(t, null); n++; } }
                    return $"fired {n} growth timer(s)";
                }
            case "farmrank":   // each farming recipe: sell value of one harvest, stock, and whether the plot could plant it now
                {
                    var fc = g!.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Farming.FarmingEntity>().FirstOrDefault()?.Passive;
                    var bk = g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
                    if (fc == null) return "no farming";
                    var rows = new List<string>();
                    foreach (var cat in fc.ActiveCategories.Values)
                        foreach (var r in cat.Recipes)
                        {
                            var price = bk.ItemSales.GetItemStats(r.Product.Item).PricePerItem.Value;
                            rows.Add($"{cat.Data.DisplayName}: {r.DisplayName}  price={price} x{r.Product.Quantity}  stock={bk.Inventory.GetQuantity(r.Product.Item)}  xp={r.BaseExperience}  interval={r.BaseInterval}");
                        }
                    return string.Join("\n", rows);
                }
            case "hp": return $"hp%={Skills.PlayerHpPercent(g!)} food={Skills.FoodCount(g!)}";
            case "guard":
                {   // guard [sell-][skip-]hp|food|bag|item value [item name]   (or: guard clear); sell- = sell the junk list first (bag)
                    if (arg == "clear") { _model.Guards.Clear(); _model.Touch(); return "guards cleared"; }
                    var p = arg.Split(' ', 3); bool sell = p[0].StartsWith("sell-"); p[0] = p[0].Replace("sell-", ""); bool skip = p[0].StartsWith("skip-"); p[0] = p[0].Replace("skip-", ""); var k = p[0] switch { "hp" => GuardKind.HpBelow, "food" => GuardKind.FoodBelow, "bag" => GuardKind.BagSlotsBelow, "ammo" => GuardKind.AmmoBelow, "prayer" => GuardKind.PrayerBelow, "gold" => GuardKind.GoldBelow, _ => GuardKind.ItemBelow };
                    var it = k == GuardKind.ItemBelow ? Skills.AllItems(g!).First(i => i.Name.Equals(p[2], StringComparison.OrdinalIgnoreCase)) : default;
                    _model.AddGuard(new Guard { Kind = k, SkipStep = skip, SellJunk = sell, Value = int.Parse(p[1]), ItemId = it.Id ?? "", ItemName = it.Name ?? "" }); return "guard added";
                }
            case "elapsed": _runner.DevSetElapsed(double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture) * 60000); return _runner.Status;   // elapsed <minutes>: the running step has been going this long
            case "restart-sim": _runner.SimulateRestart(); return "simulated";
            case "save": _window.Saved.Save(arg); return "saved " + arg;
            case "load": if (_runner.State == RunnerState.Running) _runner.Pause(); return _window.Saved.Load(arg) ? "loaded" : "no such queue";
            case "saved": return string.Join(", ", _window.Saved.Names);
            case "code": return _window.Saved.ExportCode();
            case "import": return _window.Saved.Import(arg.Split(' ', 2)[1], arg.Split(' ', 2)[0], out var why) ? "imported" : why;
            case "loadouts": return string.Join(", ", Skills.Loadouts(g!).Select(l => l.Id + "=" + l.Name));
            case "belt":
                {   // belt : toolbelt items (id, name, owned, equipped) and each toolbelt's slots
                    var bank = g!.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
                    var o = new System.Text.StringBuilder();
                    foreach (var c in bank.ToolbeltComponents.RegisteredComponents) o.Append($"{c.Toolbelt.Config.GetType().Name}: {c.Toolbelt.Config.ToolbeltSlots.Count()} slots\n");
                    foreach (var it in g.Data.GetDataRegistryOutput<GamesByMalcs.Melvor2.Data.Items.Item>().GetAllObjects())
                        if (it.Capabilities.TryGet<GamesByMalcs.Melvor2.Components.Toolbelt.ToolbeltCapability>(out var cap))
                            o.Append($"{it.Id} {it.DisplayName} owned={bank.Inventory.GetQuantity(it)} usable={bank.ToolbeltComponents.RegisteredComponents.Any(c => c.Toolbelt.GetAvailableSlotsForItem(it).Count > 0)} worn={bank.ToolbeltComponents.RegisteredComponents.Sum(c => c.Toolbelt.GetEquippedQuantity(it))}\n");
                    return o.ToString();
                }
            case "worn": return string.Join(", ", g!.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Combat.CombatEntity>().First().Equipment.EquippedItems.Select(x => ((GamesByMalcs.Melvor2.Data.Items.Item)x).DisplayName.ToString()));
            case "tab": _window.ShowTab(int.Parse(arg)); return "tab " + arg;
            case "example": { var m = _window.AddExample(int.Parse(arg)); return m == "" ? "example added" : m; }
            case "notify": _runner.Notify?.Send("Test", arg == "" ? "This is a test notification." : arg, false); return "sent";
            case "repeat": { var p2 = arg.Split(' '); var gid = _model.Entries[int.Parse(p2[0]) - 1].GroupId; if (gid == "") return "not in a group"; _model.SetGroupRepeat(gid, int.Parse(p2[1])); return "repeat set"; }
            case "history": return _window.History == null ? "none" : string.Join("\n", _window.History.Items.TakeLast(5).Select(h => $"{h.Outcome} {h.Skill}:{h.Target} {h.Ms / 1000:0}s xp={h.Xp:0} items={h.Items}"));
            case "compact": _window.SetCompact(arg != "off"); return "compact " + (arg != "off" ? "on" : "off");
            case "section": _window.OpenSection(int.Parse(arg)); return "section " + arg;
            case "runfrom": _runner.RunFrom(_model.Entries[int.Parse(arg) - 1]); return _runner.Status;
            case "select": { var ix = arg.Split(',').Select(x => int.Parse(x) - 1).ToList(); _window.DevSelect(ix); return "selected " + arg; }
            case "plan": { var p = arg.Split('|'); var it = Skills.AllItems(g!).First(i => i.Name.Equals(p[0], StringComparison.OrdinalIgnoreCase)); return _window.RunPlan(g!, it.Id, int.Parse(p[1]), p.Length > 2 && p[2] == "add"); }
            case "ingr": return string.Join("\n", Skills.All(g!).Where(t => t.Name.Contains(arg, StringComparison.OrdinalIgnoreCase)).Select(t => $"{t.Skill}/{t.Name} prod={t.Product?.DisplayName} qty={t.ProductQty} provides={string.Join("/", (t.Provides?.Invoke() ?? Enumerable.Empty<GamesByMalcs.Melvor2.Data.Items.Item>()).Select(i => i.DisplayName))} unlocked={t.Unlocked} ing=[{string.Join(", ", (t.Ingredients?.Invoke() ?? new()).Select(x => x.Qty + " " + x.Item.DisplayName))}]"));
            case "drag": { var ix = arg.Split(' '); return _window.DevDrag(int.Parse(ix[0]), int.Parse(ix[1]), ix.Length > 2 && ix[2] == "hold"); }
            case "peek": return _window.DevPeek(int.Parse(arg));
            case "peekend2": return _window.DevPeekAtEnd();
            case "ghost": return _window.DevGhost(arg == "up");
            case "peekcommit": { _window.DevPeekCommit(); return "committed"; }
            case "peekend": { _window.DevPeekEnd(); return "ok"; }
            case "dragend": { _window.DevDragEnd(); return "released"; }
            case "mv": { var ix = arg.Split(' '); var src = ix[0].Split(',').Select(x => _model.Entries[int.Parse(x) - 1]).ToList(); _model.MoveTo(src, _model.Entries[int.Parse(ix[1]) - 1]); return "moved"; }
            case "copy": _window.CopySteps(); return "copied";
            case "paste": _window.PasteSteps(); return "pasted";
            case "multi": { var ix = arg.Split(' ', 2); var sel = ix[1].Split(',').Select(x => _model.Entries[int.Parse(x) - 1]).ToList();
                if (ix[0] == "up") _model.MoveMany(sel, -1); else if (ix[0] == "down") _model.MoveMany(sel, 1); else if (ix[0] == "dup") _model.Duplicate(sel); else if (ix[0] == "rm") _model.RemoveMany(sel); return "ok"; }
            case "idle": { if (arg == "clear") { _model.Idle = null; _model.Touch(); return "idle cleared"; }
                var p = arg.Split('|'); var t = Skills.All(g!).First(x => x.Skill == p[0] && x.Name == p[1]);
                _model.Idle = new IdleAction { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name }; _model.Touch(); return "idle " + t.Name; }
            case "est": { var all = Skills.All(g!); return string.Join("\n", _model.Entries.Select((e, i) => $"{i + 1}. {(_runner.Estimate(e, all.FirstOrDefault(t => t.Skill == e.Skill && t.Id == e.TargetId)) is double ms ? Pace.Format(ms) + $" ({ms / 1000:0}s)" : "?")}")); }
            case "stop": g!.ActionManager.TryStopActive(true); return "stopped";
            case "cant": return "cannot attack: '" + Skills.CannotAttack(g!) + "' deaths=" + Skills.DeathCount;
            case "death-sim": Skills.DeathCount++; return "deaths=" + Skills.DeathCount;
            case "rm": { var i = int.Parse(arg) - 1; _model.Remove(_model.Entries[i]); return "removed"; }
            case "give":
                {   // give itemId qty : put items into the bank (to repair a mistake of ours, not for the mod's use)
                    var a = arg.Split(' '); var bank = g!.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().First();
                    if (!g.Data.TryGetObject<GamesByMalcs.Melvor2.Data.Items.Item>(a[0], out var it) || it == null) return "unknown item";
                    int added = bank.Inventory.AddQuantity(it, int.Parse(a[1]), default); return $"added {added}, now {bank.Inventory.GetQuantity(it)}";
                }
            case "dmove": { var x = arg.Split(' '); return _window.DevMove(x[0], x[1], x.Length < 3 || x[2] != "after"); }
            case "undo": return _window.DevUndo();
            case "metrics": return _window.DevMetrics();
            case "mem": {   // memory: .NET heap, Godot static/texture/buffer usage, node and object counts
                var gi = GC.GetGCMemoryInfo(); double mb = 1048576.0;
                string P(Godot.Performance.Monitor m) => (Godot.Performance.GetMonitor(m) / mb).ToString("0") + " MB";
                return $"managed live={GC.GetTotalMemory(false) / mb:0} MB heap={gi.HeapSizeBytes / mb:0} MB committed={gi.TotalCommittedBytes / mb:0} MB gen2={GC.CollectionCount(2)}\n"
                     + $"godot static={Godot.OS.GetStaticMemoryUsage() / mb:0} MB (peak {Godot.OS.GetStaticMemoryPeakUsage() / mb:0}) texture={P(Godot.Performance.Monitor.RenderTextureMemUsed)} buffer={P(Godot.Performance.Monitor.RenderBufferMemUsed)} video={P(Godot.Performance.Monitor.RenderVideoMemUsed)}\n"
                     + $"nodes={Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectNodeCount)} objects={Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectCount)} resources={Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectResourceCount)} orphans={Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectOrphanNodeCount)}";
            }
            case "group": { _window.DevGroup(); return "grouped"; }
            case "ungroup": { _window.DevUngroup(); return "ungrouped"; }
            case "rename": { _window.DevRename(arg); return "renamed"; }
            case "fold": return _window.DevFold();
            case "form": return _window.DevForm(arg, false);
            case "addform": return _window.DevForm(arg, true);
            case "reset": _model.ResetAll(); return "reset";
            case "clear": _model.Entries.Clear(); _model.Touch(); return "cleared";
            case "start": _runner.Start(); return _runner.Status;
            case "pause": _runner.Pause(); return _runner.Status;
            case "state":
                return $"runner={_runner.State} status='{_runner.Status}'\n" + string.Join("\n", _model.Entries.Select((e, i) => $"  {i + 1}. [{e.State}] {e.Skill}: {e.TargetName} {e.Describe(null)} {e.DescribeWhen(null)} note='{e.Note}'"));
            case "mode": _window.DevMode(int.Parse(arg)); return "mode " + arg;
            case "gform": return _window.DevGuardForm(arg);
            case "iform": return _window.DevIdleForm(arg);
            case "plus": return _window.DevPlus(arg);
            case "reflect":
                {   // reflect Namespace.Type : list public members (to learn the game's API)
                    var ty = typeof(Game).Assembly.GetTypes().FirstOrDefault(x => x.FullName == arg || x.Name == arg); if (ty == null) return "no such type";
                    var fl = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
                    return ty.FullName + " : " + ty.BaseType?.Name + "\n" + string.Join("\n", ty.GetMembers(fl).Where(m => m is not System.Reflection.MethodInfo { IsSpecialName: true }).Select(m => m.MemberType + " " + m.ToString()));
                }
            case "addstep":
                {   // addstep Skill|Target|Rule|Value[|When|WhenValue]   (Rule/When are enum names)
                    var p = arg.Split('|'); var t = Skills.All(g!).First(x => x.Skill == p[0] && x.Name == p[1]);
                    var e = new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name, Rule = Enum.Parse<RuleType>(p[2]), Value = int.Parse(p[3]) };
                    if (p.Length > 5) { e.When = Enum.Parse<WhenType>(p[4]); e.WhenValue = int.Parse(p[5]); }
                    _model.Add(e); return "added " + _model.Entries.Count;
                }
            case "keep":
                {   // keep <group name> on|off|enable|disable
                    var a2 = arg.Split(' '); var gid = _model.Entries.FirstOrDefault(e => e.GroupName == a2[0])?.GroupId; if (gid == null) return "no such group";
                    if (a2[1] is "on" or "off") _model.SetGroupKeep(gid, a2[1] == "on"); else _model.SetGroupOff(gid, a2[1] == "disable");
                    if (a2[1] is "on" or "enable") _runner.WakeIfWaiting();
                    return "ok";
                }
            case "targets": return string.Join(", ", Skills.All(g!).Where(t => t.Unlocked && t.Skill == arg).Select(t => t.Name));
            case "items": return string.Join(", ", Skills.AllItems(g!).Where(i => i.Name.Contains(arg, StringComparison.OrdinalIgnoreCase)).Take(15).Select(i => $"{i.Name}={Skills.CountItem(g!, i.Id)}"));
            case "tree":
                {   // tree depth [name filter]: dump the scene tree (names, types, visibility, global rects)
                    var a = arg.Split(' ', 2); int depth = int.Parse(a[0]); var f = a.Length > 1 ? a[1] : "";
                    var sb = new System.Text.StringBuilder();
                    void Dump(Godot.Node n, int d, bool on)
                    {
                        on |= f == "" || n.Name.ToString().Contains(f, StringComparison.OrdinalIgnoreCase);
                        if (on) sb.Append(new string(' ', d)).Append(n.Name).Append(" : ").Append(n.GetType().Name).Append(n is Godot.Control c ? $" vis={c.IsVisibleInTree()} {c.GetGlobalRect()}" : "").Append(n is Godot.BaseButton b ? $" '{(b as Godot.Button)?.Text}'" : "").Append('\n');
                        if (d < depth + (on && f != "" ? 0 : 0)) foreach (var ch in n.GetChildren()) Dump(ch, d + 1, on);
                    }
                    Dump(((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root, 0, false);
                    return sb.ToString();
                }
            case "tree2":
                {   // tree2 depth nodePath : like tree from a node path, with styleboxes / textures / theme info, ignoring visibility
                    var a = arg.Split(' ', 2); int depth = int.Parse(a[0]);
                    var start = ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root.GetNodeOrNull(a[1]);
                    if (start == null) return "no such node";
                    var sb = new System.Text.StringBuilder();
                    string Box(Godot.Control c, string name)
                    {
                        if (!c.HasThemeStylebox(name)) return "";
                        var b = c.GetThemeStylebox(name);
                        string tex = b is Godot.StyleBoxTexture t ? " tex=" + t.Texture?.ResourcePath + " margins=" + t.TextureMarginLeft + "/" + t.TextureMarginTop + " content=" + t.ContentMarginLeft + "/" + t.ContentMarginTop : b is Godot.StyleBoxFlat f ? " flat=" + f.BgColor : "";
                        return $" {name}:{b.GetType().Name}{tex}";
                    }
                    void Dump(Godot.Node n, int d)
                    {
                        sb.Append(new string(' ', d)).Append(n.Name).Append(" : ").Append(n.GetType().Name);
                        if (n is Godot.Control c)
                        {
                            sb.Append($" vis={c.Visible} {c.GetGlobalRect()} min={c.CustomMinimumSize} anchors={c.AnchorLeft},{c.AnchorTop},{c.AnchorRight},{c.AnchorBottom}");
                            if (n is Godot.PanelContainer || n is Godot.Panel) sb.Append(Box(c, "panel"));
                            if (n is Godot.BaseButton) sb.Append(Box(c, "normal")).Append(Box(c, "hover")).Append(Box(c, "pressed"));
                            if (n is Godot.Label l) sb.Append($" '{l.Text}' size={c.GetThemeFontSize("font_size")}");
                            if (n is Godot.Button bt) sb.Append($" '{bt.Text}'");
                            if (n is Godot.TextureRect tr) sb.Append(" tex=" + tr.Texture?.ResourcePath);
                            if (n is Godot.ColorRect cr) sb.Append(" color=" + cr.Color);
                            if (c.Theme != null) sb.Append(" THEME=" + c.Theme.ResourcePath);
                        }
                        sb.Append('\n');
                        if (d < depth) foreach (var ch in n.GetChildren()) Dump(ch, d + 1);
                    }
                    Dump(start, 0); return sb.ToString();
                }
            case "font": {   // font [nodeName] : fonts of labels / buttons below the first node with that name (default: root), plus ours
                var sb = new System.Text.StringBuilder();
                var root = ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root;
                Godot.Node start = arg == "" ? root : root.FindChild(arg, true, false);
                if (start == null) return "no node " + arg;
                string LS(Godot.Control c)
                {
                    if (c is not Godot.Label lb || lb.LabelSettings == null) return "";
                    var ls = lb.LabelSettings; var ft = ls.Font;
                    return " LS(font=" + System.IO.Path.GetFileName(ft?.ResourcePath ?? "-") + " " + ft?.GetType().Name + " " + ft?.GetFontStyleName() + " size=" + ls.FontSize + " color=" + ls.FontColor + " outline=" + ls.OutlineSize + " shadow=" + ls.ShadowSize + " shcolor=" + ls.ShadowColor + " shoff=" + ls.ShadowOffset + " linesp=" + ls.LineSpacing + ")";
                }
                void F(Godot.Control c, string what)
                {
                    string ty = c is Godot.Button ? "Button" : "Label";
                    var f = c.GetThemeFont("font", ty);
                    string txt = c is Godot.Label l ? l.Text : c is Godot.Button b ? b.Text : "";
                    sb.Append($"{what}: '{txt}' {c.Name} {f?.GetType().Name} {System.IO.Path.GetFileName(f?.ResourcePath ?? "")} {f?.GetFontName()} {f?.GetFontStyleName()} size={c.GetThemeFontSize("font_size", ty)} color={c.GetThemeColor("font_color", ty)} outline={c.GetThemeConstant("outline_size", ty)} outcolor={c.GetThemeColor("font_outline_color", ty)} variation={c.ThemeTypeVariation}{LS(c)}\n");
                }
                int n = 0;
                void W(Godot.Node x) { if (n >= 40) return; if (x is Godot.Label or Godot.Button && x is Godot.Control c && c.IsVisibleInTree() && c.GetPath().ToString().Length > 0) { F(c, "game"); n++; } foreach (var ch in x.GetChildren()) W(ch); }
                W(start);
                if (_window.SampleLabel != null) F(_window.SampleLabel, "ours");
                return sb.ToString(); }
            case "size": { var a = arg.Split(' '); if (a.Length == 2) _window.SetSize(float.Parse(a[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture)); return _window.CurrentSize.ToString(); }
            case "ls": return string.Join(", ", Godot.DirAccess.GetFilesAt(arg));
            case "emit": {   // emit signal nodePath
                var a = arg.Split(' ', 2); var n = ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root.GetNodeOrNull(a[1]); if (n == null) return "no node"; n.EmitSignal(a[0]); return "emitted"; }
            case "styles": {   // styles nodePath: theme styleboxes/colors a control has (by name)
                var c = ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root.GetNodeOrNull<Godot.Control>(arg); if (c == null) return "no control";
                var o = new System.Text.StringBuilder(c.GetType().BaseType?.FullName + "\n");
                foreach (var nm in new[] { "normal", "hover", "pressed", "disabled", "focus", "panel", "hover_pressed" })
                    if (c.HasThemeStylebox(nm)) { var b = c.GetThemeStylebox(nm); o.Append(nm + ": " + b.GetType().Name + (b is Godot.StyleBoxTexture t ? " " + t.Texture?.ResourcePath + " modulate=" + t.ModulateColor : b is Godot.StyleBoxFlat f ? " " + f.BgColor : "") + "\n"); }
                return o.ToString(); }
            case "props": {   // props nodePath name,name,...
                var a = arg.Split(' ', 2); var n = ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root.GetNodeOrNull(a[0]); if (n == null) return "no node";
                return string.Join("\n", a[1].Split(',').Select(k => k + " = " + n.Get(k))) + "\n" + string.Join(", ", n.GetPropertyList().Select(d => d["name"].AsString()).Where(x => x.Length > 0).Take(80)); }
            case "find":
                {   // find text: paths + types of every node whose Text contains it
                    var sb = new System.Text.StringBuilder();
                    void Walk(Godot.Node n)
                    {
                        var t = n is Godot.Button b ? b.Text : n is Godot.Label l ? l.Text : null;
                        if (t != null && t.Contains(arg, StringComparison.OrdinalIgnoreCase)) { sb.Append(n.GetPath()).Append(" : ").Append(n.GetType().FullName).Append(" > ").Append(n.GetParent()?.GetType().FullName).Append(" vis=").Append((n as Godot.CanvasItem)?.IsVisibleInTree()).Append('\n'); }
                        foreach (var c in n.GetChildren()) Walk(c);
                    }
                    Walk(((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root); return sb.ToString();
                }
            case "ui-search": _window.Search(arg); return "ok";
            case "junk":
                {   // junk add <item name> | junk clear: the junk list sold by a "sell junk" bank rule
                    if (arg == "clear") { _model.Junk.Clear(); _model.Touch(); return "junk list cleared"; }
                    var name = arg.StartsWith("add ") ? arg[4..] : arg;
                    var it = Skills.AllItems(g!).First(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    _model.Junk.Add(new JunkItem { ItemId = it.Id, ItemName = it.Name }); _model.Touch(); return "junk: " + it.Name;
                }
            case "choose":
                {   // choose <optionButtonPath> <index>: pick an item the way the drop-down's popup does (Select + item_selected)
                    var a = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    var ob = ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root.GetNodeOrNull<Godot.OptionButton>(a[0]);
                    if (ob == null) return "no option button"; int i = int.Parse(a[1]);
                    ob.Select(i); ob.EmitSignal(Godot.OptionButton.SignalName.ItemSelected, (long)i); return $"chose {i}: {ob.GetItemText(i)}";
                }
            case "mouse":
                {   // mouse move|down|up|click <nodePath> [dx dy]: real mouse input through Godot's input pipeline at a node's centre
                    // (+ offset in canvas px), so hover, tooltips, clicks and buttons run exactly as for the player's mouse
                    var a = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (a.Length < 2) return "usage: mouse move|down|up|click <nodePath> [dx dy]";
                    var c = ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root.GetNodeOrNull<Godot.Control>(a[1]);
                    if (c == null) return "no control";
                    var at = c.GetGlobalRect().GetCenter();
                    if (a.Length >= 4) at += new Godot.Vector2(float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture), float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture));
                    var win = c.GetViewport().GetScreenTransform() * at;   // canvas -> window pixels, what an OS mouse event carries
                    void Motion() => Godot.Input.ParseInputEvent(new Godot.InputEventMouseMotion { Position = win, GlobalPosition = win });
                    void Button(bool down) => Godot.Input.ParseInputEvent(new Godot.InputEventMouseButton { Position = win, GlobalPosition = win, ButtonIndex = Godot.MouseButton.Left, Pressed = down, ButtonMask = down ? Godot.MouseButtonMask.Left : 0 });
                    switch (a[0]) { case "move": Motion(); break; case "down": Motion(); Button(true); break; case "up": Button(false); break; case "click": Motion(); Button(true); Button(false); break; default: return "move|down|up|click"; }
                    return $"{a[0]} at canvas {at} window {win}";
                }
            case "add":
                {
                    var p = arg.Split('|');
                    var t = Skills.All(g!).First(x => x.Skill == p[0] && x.Name == p[1]);
                    var e = new QueueEntry { Skill = t.Skill, TargetId = t.Id, TargetName = t.Name, Rule = Enum.Parse<RuleType>(p[2]), Value = int.Parse(p[3]),
                        When = Enum.Parse<WhenType>(p[4]), WhenValue = int.Parse(p[5]) };
                    if (p.Length > 6 && p[6] != "")
                    {
                        var it = Skills.AllItems(g!).First(i => i.Name.Equals(p[6], StringComparison.OrdinalIgnoreCase));
                        e.ItemId = it.Id; e.ItemName = it.Name;
                    }
                    // optional 8th field: extra goals, "Rule:Value;Rule:Value"
                    if (p.Length > 7 && p[7] != "") e.Extra = p[7].Split(';').Select(x => x.Split(':')).Select(x => new Goal { Rule = Enum.Parse<RuleType>(x[0]), Value = int.Parse(x[1]) }).ToList();
                    // optional 9th field: loadout name
                    if (p.Length > 8 && p[8] != "") { var l = Skills.Loadouts(g!).First(x => x.Name == p[8]); e.Loadout = l.Id; e.LoadoutName = l.Name; }
                    _model.Add(e); return "added " + e.TargetName;
                }
            default: return "unknown";
        }
    }
}
