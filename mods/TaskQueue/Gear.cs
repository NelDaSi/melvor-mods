using GamesByMalcs.Melvor2;
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Entities.Combat;

namespace TaskQueue;


/// <summary>What the phone page shows and changes for gear, loadouts, prayers and spells.</summary>
public static class Gear
{
    private static CombatEntity? Cb(Game g) => g.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();

    public static object? Info(Game g)
    {
        var cb = Cb(g); if (cb == null) return null;
        var slots = new List<object>();
        try
        {
            foreach (var s in cb.Equipment.Config.EquipmentSlots)
                if (cb.Equipment.TryGetActiveSlot(s, out var a))
                    slots.Add(new { id = s.Id, slot = s.DisplayName.ToString(), itemId = a.IsOccupied ? a.Equipped.Item.Id : null, icon = a.IsOccupied ? "i:" + a.Equipped.Item.Id : null, item = a.IsOccupied ? a.Equipped.Item.DisplayName.ToString() : null, qty = a.IsOccupied ? a.Quantity : 0 });
        }
        catch (Exception e) { Skills.Log?.Invoke("gear slots: " + e.Message); }

        var loadouts = new List<object>();
        try
        {
            var cur = cb.Loadouts.CurrentLoadout;
            foreach (var l in cb.Loadouts.ActiveLoadouts.Values)
                loadouts.Add(new { id = l.Data.LocalId, name = string.IsNullOrWhiteSpace(l.Name) ? l.Data.DisplayName.ToString() : l.Name, unlocked = l.IsUnlocked, current = ReferenceEquals(l, cur) });
        }
        catch (Exception e) { Skills.Log?.Invoke("gear loadouts: " + e.Message); }

        var prayers = new List<object>();
        try
        {
            foreach (var p in cb.Prayer.ActivePrayers.Values)
                prayers.Add(new { icon = "p:" + p.Data.LocalId, id = p.Data.LocalId, name = p.DisplayName.ToString(), on = cb.Prayer.IsPrayerSelected(p.Data), unlocked = p.UnlockRequirements.AreMet, cost = p.Data.Cost.Quantity });
        }
        catch (Exception e) { Skills.Log?.Invoke("gear prayers: " + e.Message); }

        var spells = new List<object>(); string? book = null; bool canSpells = false;
        try
        {
            canSpells = cb.MagicSpells.CanUseSpells;
            book = cb.MagicSpells.SelectedSpellBook?.DisplayName.ToString();
            foreach (var s in cb.MagicSpells.ActiveSpells.Values)
                spells.Add(new { icon = "s:" + s.Data.LocalId, id = s.Data.LocalId, name = s.Data.DisplayName.ToString(), on = s.IsSelected, ok = s.IsAvailable, book = s.Book.DisplayName.ToString() });
        }
        catch (Exception e) { Skills.Log?.Invoke("gear spells: " + e.Message); }
        return new { slots, loadouts, prayers, spells, spellBook = book, canSpells, prayerPoints = Skills.PrayerPoints(g) };
    }

    private static GamesByMalcs.Melvor2.Entities.Bank.BankEntity? BankOf(Game g) => g.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Bank.BankEntity>().FirstOrDefault();

    /// <summary>The bank's items that fit a slot (and that the character may wear), for the phone's "change this" list.</summary>
    public static object Options(Game g, string slotId)
    {
        var cb = Cb(g); var bank = BankOf(g);
        var list = new List<object>();
        if (cb == null || bank == null) return new { items = list };
        foreach (var st in bank.Inventory.Stacks)
        {
            if (st.IsPlaceholder || st.Quantity <= 0) continue;
            try
            {
                var slots = cb.Equipment.GetAvailableSlotsForItem(st.Item);
                if (!slots.Any(x => x.Slot.Slot.Id == slotId)) continue;
                list.Add(new { id = st.Item.Id, name = st.Item.DisplayName.ToString(), icon = "i:" + st.Item.Id, qty = st.Quantity });
            }
            catch { }
        }
        return new { items = list.Take(60).ToList() };
    }

    public static (bool, string) Equip(Game g, string itemId, string slotId)
    {
        var cb = Cb(g); var bank = BankOf(g); if (cb == null || bank == null) return (false, "no character");
        if (!g.Data.TryGetObject<GamesByMalcs.Melvor2.Data.Items.Item>(itemId, out var item) || item == null) return (false, "Unknown item.");
        int have = bank.Inventory.GetQuantity(item); if (have <= 0) return (false, "None left in the bank.");
        var slot = cb.Equipment.GetAvailableSlotsForItem(item).FirstOrDefault(x => x.Slot.Slot.Id == slotId);
        if (slot == null) return (false, "That item does not fit there (or its requirements are not met).");
        bank.ItemEquipping.EquipItem(item, have, slot.Slot.Slot);
        bool ok = cb.Equipment.IsItemEquipped(item);
        return ok ? (true, "Equipped " + item.DisplayName) : (false, "The game did not equip it.");
    }

    public static (bool, string) Unequip(Game g, string itemId)
    {
        var cb = Cb(g); if (cb == null) return (false, "no character");
        if (!g.Data.TryGetObject<GamesByMalcs.Melvor2.Data.Items.Item>(itemId, out var item) || item == null) return (false, "Unknown item.");
        bool ok = cb.Equipment.TryUnequipItem(item);
        return ok ? (true, "Took off " + item.DisplayName) : (false, "Could not take it off (is the bank full?).");
    }

    public static (bool, string) Loadout(Game g, string id)
    {
        var cb = Cb(g); if (cb == null) return (false, "no character");
        var l = cb.Loadouts.ActiveLoadouts.Values.FirstOrDefault(x => x.Data.LocalId == id);
        if (l == null) return (false, "unknown loadout"); if (!l.IsUnlocked) return (false, "that loadout is locked");
        cb.Loadouts.SwapToLoadout(l.Data); return (true, "Switched loadout");
    }

    public static (bool, string) Prayer(Game g, string id)
    {
        var cb = Cb(g); if (cb == null) return (false, "no character");
        var p = cb.Prayer.ActivePrayers.Values.FirstOrDefault(x => x.Data.LocalId == id);
        if (p == null) return (false, "unknown prayer"); if (!p.UnlockRequirements.AreMet) return (false, "prayer is locked");
        cb.Prayer.TogglePrayer(p.Data);
        return (true, cb.Prayer.IsPrayerSelected(p.Data) ? $"{p.DisplayName} on" : $"{p.DisplayName} off");
    }

    public static (bool, string) Spell(Game g, string id)
    {
        var cb = Cb(g); if (cb == null) return (false, "no character");
        var s = cb.MagicSpells.ActiveSpells.Values.FirstOrDefault(x => x.Data.LocalId == id);
        if (s == null) return (false, "unknown spell"); if (!s.IsAvailable) return (false, "spell not available");
        cb.MagicSpells.SelectSpell(s.Data); return (true, $"{s.Data.DisplayName} selected");
    }

    // ---- icons ----
    private static readonly Dictionary<string, string> IconCache = new();

    /// <summary>PNG (base64) for a key like "i:ItemId", "e:Area/Enemy", "p:Prayer", "s:Spell"; null if unknown. Cached.</summary>
    public static string? Icon(Game g, string key)
    {
        if (IconCache.TryGetValue(key, out var hit)) return hit;
        string? png = null;
        try
        {
            Godot.Texture2D? tex = null; int max = 64;
            var cb = Cb(g); int c = key.IndexOf(':'); string kind = c > 0 ? key[..c] : "", id = c > 0 ? key[(c + 1)..] : key;
            if (kind == "i" && g.Data.TryGetObject<GamesByMalcs.Melvor2.Data.Items.Item>(id, out var it) && it != null) tex = it.Icon;
            else if (kind == "k") tex = SkillIcon(g, id);
            else if (kind == "p" && cb != null) tex = cb.Prayer.ActivePrayers.Values.FirstOrDefault(x => x.Data.LocalId == id)?.Icon;
            else if (kind == "s" && cb != null) tex = cb.MagicSpells.ActiveSpells.Values.FirstOrDefault(x => x.Data.LocalId == id)?.Data.Icon;
            else if (kind == "e" && cb != null)
            {
                var parts = id.Split('/'); max = 96;
                foreach (var active in cb.Areas.ActiveAreas.Values)
                    if (active.Area is GamesByMalcs.Melvor2.Components.CombatAreas.CombatArea area && area.LocalId == parts[0])
                        tex = area.Enemies.FirstOrDefault(e => e.LocalId == parts.ElementAtOrDefault(1))?.Sprite;
            }
            if (tex != null)
            {
                var img = tex.GetImage();
                if (img != null)
                {
                    int w = img.GetWidth(), h = img.GetHeight(), big = Math.Max(w, h);
                    if (big > max) { double k = (double)max / big; img.Resize(Math.Max(1, (int)(w * k)), Math.Max(1, (int)(h * k)), Godot.Image.Interpolation.Bilinear); }
                    png = Convert.ToBase64String(img.SavePngToBuffer());
                }
            }
        }
        catch (Exception e) { Skills.Log?.Invoke("icon " + key + ": " + e.Message); }
        if (png != null) IconCache[key] = png;   // misses are not cached so a later load can succeed
        return png;
    }

    /// <summary>How far through the current action cycle the game is (0..1) and how long a cycle takes, for the live bar.</summary>
    public static object? Cycle(Game g)
    {
        try
        {
            var cb = Cb(g);
            if (cb != null && cb.Action.IsStarted) { var t = cb.Action.ActionTimer; if (t != null && t.IsRunning) return new { f = t.Progress, d = t.WaitTime }; }
            foreach (var o in g.Entities.GetAllObjects())
                foreach (var p in PropsOf(o.GetType()))
                    if (p.GetValue(o) is GamesByMalcs.Melvor2.Components.Actions.ActionComponent a && a.IsStarted)
                    { var t = a.ActionTimer; if (t != null && t.IsRunning) return new { f = t.Progress, d = t.WaitTime }; }
        }
        catch (Exception ex) { Diag.Swallowed("Gear.ActionProgress", ex); }
        return null;
    }
    private static readonly Dictionary<Type, System.Reflection.PropertyInfo[]> _props = new();
    private static System.Reflection.PropertyInfo[] PropsOf(Type t)
    {
        if (!_props.TryGetValue(t, out var ps))
            _props[t] = ps = t.GetProperties().Where(p => p.GetIndexParameters().Length == 0 && typeof(GamesByMalcs.Melvor2.Components.Actions.ActionComponent).IsAssignableFrom(p.PropertyType)).ToArray();
        return ps;
    }

    // ---- skills overview ----
    private static IEnumerable<(string Name, object Entity, GamesByMalcs.Melvor2.Components.Experience.ExperienceComponent Xp)> SkillEntities(Game g)
    {
        foreach (var o in g.Entities.GetAllObjects())
        {
            var t = o.GetType();
            var xp = t.GetProperty("Experience")?.GetValue(o) as GamesByMalcs.Melvor2.Components.Experience.ExperienceComponent; if (xp == null) continue;
            var name = t.GetProperty("DisplayName")?.GetValue(o)?.ToString(); if (string.IsNullOrEmpty(name)) continue;
            yield return (name, o, xp);
        }
    }

    public static object SkillList(Game g)
    {
        var list = new List<object>();
        try
        {
            foreach (var (name, o, xp) in SkillEntities(g))
            {
                var (cur, need) = xp.ProgressToNextLevel;
                list.Add(new { name, level = xp.Level, cap = xp.LevelCap, frac = need > 0 ? Math.Clamp(cur / need, 0, 1) : 1.0, icon = "k:" + name });
            }
        }
        catch (Exception e) { Skills.Log?.Invoke("skill list: " + e.Message); }
        return list;
    }

    private static Godot.Texture2D? SkillIcon(Game g, string name)
    {
        foreach (var (n, o, _) in SkillEntities(g))
            if (n == name) { var path = o.GetType().GetProperty("IconPath")?.GetValue(o) as string; if (!string.IsNullOrEmpty(path)) return Godot.GD.Load<Godot.Texture2D>(path); }
        return null;
    }
}
