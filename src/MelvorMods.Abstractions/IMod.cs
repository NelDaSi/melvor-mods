namespace MelvorMods;

/// <summary>Entry point every mod module implements. Exactly one public implementation per mod assembly.</summary>
public interface IMod
{
    /// <summary>Called once, after the loader has found the mod. Keep it fast; hook game events here.</summary>
    void Initialize(IModContext context);

    /// <summary>Called on game shutdown (best effort).</summary>
    void Shutdown() { }
}

/// <summary>What the loader gives a mod. Grow this surface carefully: mods depend on it.</summary>
public interface IModContext
{
    ModManifest Manifest { get; }
    /// <summary>Directory the mod was loaded from.</summary>
    string ModDirectory { get; }
    /// <summary>Per-mod writable data directory (config, saved queues).</summary>
    string DataDirectory { get; }
    IModLog Log { get; }
    /// <summary>Game assembly (GamesByMalcs.Melvor2), once loaded.</summary>
    System.Reflection.Assembly? GameAssembly { get; }
    /// <summary>Fires every game frame on the main thread (Godot SceneTree.ProcessFrame). Handler exceptions are caught and logged.</summary>
    event Action? Frame;
}

public interface IModLog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? ex = null);
}
