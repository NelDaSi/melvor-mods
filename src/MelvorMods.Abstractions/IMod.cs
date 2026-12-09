namespace MelvorMods;

/// <summary>Entry point every mod module implements. Exactly one public implementation per mod assembly.</summary>
public interface IMod
{
    /// <summary>Called once, after the loader has found the mod. Keep it fast; hook game events here.</summary>
    void Initialize(IModContext context);

    /// <summary>Called when the mod is unloaded (hot reload) and on game exit. Remove any nodes you added to the scene and persist state; frame handlers and windows are dropped by the loader.</summary>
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
    /// <summary>The running <c>GamesByMalcs.Melvor2.Game</c> (typed as object so Abstractions needs no game reference); null until a character is open. Cast it in your mod.</summary>
    object? CurrentGame { get; }
    /// <summary>Game assembly (GamesByMalcs.Melvor2), once loaded.</summary>
    System.Reflection.Assembly? GameAssembly { get; }
    /// <summary>Fires every game frame on the main thread (Godot SceneTree.ProcessFrame). Handler exceptions are caught and logged.</summary>
    event Action? Frame;
    /// <summary>
    /// Registers a toggle (typically opens/closes your window) in the Mods menu (F1) with a rebindable hotkey.
    /// The user's chosen key is persisted by the loader.
    /// </summary>
    /// <summary>The game's own UI look (panel, ribbon title, buttons) so mod windows blend in. Styles are borrowed from the game's Settings panel; plain fallbacks are used if it is not available.</summary>
    IGameStyle GameStyle { get; }
    /// <summary>This mod's options. Declare them in Initialize; the Mods window draws them in the mod's pane (with Reset), and the loader saves the values.</summary>
    IModSettings Settings { get; }
    IModWindow AddWindow(string title, Action toggle, Godot.Key defaultKey = Godot.Key.None, bool topBarButton = false);
}

public interface IModLog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? ex = null);
}

public interface IModWindow
{
    string Id { get; }
    string Title { get; }
    /// <summary>Current hotkey text, e.g. "F6" or "Ctrl+Q"; "Off" when unbound.</summary>
    string KeyLabel { get; }
    event Action? Changed;
    void Toggle();
}

public interface IGameStyle
{
    /// <summary>The textured panel background used by the game's dialogs.</summary>
    Godot.StyleBox Panel();
    /// <summary>Opaque dark fill to put behind Panel() when the window is not drawn over a dimmed backdrop (the panel texture is semi-transparent).</summary>
    Godot.StyleBox Backing();
    /// <summary>The cream title ribbon; overlap it onto the top edge of the panel.</summary>
    Godot.Control Ribbon(string text);
    Godot.Button CloseButton();
    /// <summary>Shows content like the game shows its dialogs (inside the pause-menu overlay with its dimmed backdrop and appear animation, replacing the pause menu view). Clicking outside closes it. <paramref name="closed"/> runs however it closes.</summary>
    void OpenModal(Godot.Control content, Action? closed = null);
    void CloseModal(Godot.Control content);
    bool IsModalOpen(Godot.Control content);
    /// <summary>Gives the button (or OptionButton) the game's menu-button look and returns it.</summary>
    T Button<T>(T button) where T : Godot.Button;

    /// <summary>Gives the control the game's own tooltip (instead of Godot's plain one). Tooltips inside mod windows are converted automatically; use this for controls outside them.</summary>
    void Tooltip(Godot.Control control, string text);
}

/// <summary>A mod's user-editable options. Declare each once in <c>Initialize</c> (same key = same option after a reload), then read the current value whenever you need it.</summary>
public interface IModSettings
{
    /// <summary>An ON/OFF option.</summary>
    void Toggle(string key, string title, string description, bool defaultValue);
    /// <summary>A number between <paramref name="min"/> and <paramref name="max"/>, shown as a slider with a number box. <paramref name="suffix"/> is shown after the value (" s", " %", " x").</summary>
    void Number(string key, string title, string description, double defaultValue, double min, double max, double step = 1, string suffix = "");
    /// <summary>A pick from a short list, shown as a drop-down. <paramref name="hints"/> (optional, one per option) is shown under it for the picked option. The value is the option's index.</summary>
    void Choice(string key, string title, string description, string[] options, int defaultIndex, string[]? hints = null);
    bool GetBool(string key);
    double GetNumber(string key);
    /// <summary>The index of the picked option.</summary>
    int GetChoice(string key);
    /// <summary>Change a value from the mod itself (for example a switch in the mod's own window). Unknown keys are ignored.</summary>
    void SetBool(string key, bool value);
    void SetNumber(string key, double value);
}
