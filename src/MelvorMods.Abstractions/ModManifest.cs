namespace MelvorMods;

/// <summary>Deserialised from each mod's mod.json.</summary>
public sealed class ModManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "0.0.0";
    /// <summary>One or two sentences for the Mods window.</summary>
    public string Description { get; set; } = "";
    /// <summary>Assembly file (relative to the mod folder) containing the IMod implementation.</summary>
    public string Assembly { get; set; } = "";
    /// <summary>Mod ids that must load first.</summary>
    public List<string> Dependencies { get; set; } = new();
    /// <summary>The mod's top-bar windows start pinned: they get their own button in the top bar instead of only being listed in the Mods dropdown. The user can change it per window in the Mods menu (F1).</summary>
    public bool PinTopBar { get; set; }
}
