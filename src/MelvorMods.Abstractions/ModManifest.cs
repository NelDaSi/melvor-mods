namespace MelvorMods;

/// <summary>Deserialised from each mod's mod.json.</summary>
public sealed class ModManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "0.0.0";
    /// <summary>Assembly file (relative to the mod folder) containing the IMod implementation.</summary>
    public string Assembly { get; set; } = "";
    /// <summary>Mod ids that must load first.</summary>
    public List<string> Dependencies { get; set; } = new();
}
