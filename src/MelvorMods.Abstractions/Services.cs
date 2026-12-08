using System.Collections.Concurrent;

namespace MelvorMods;

/// <summary>
/// Lets one mod offer something to another without referencing its assembly. This type lives in the shared Abstractions
/// assembly, so every mod sees the same registry. Providers register in Initialize and unregister in Shutdown.
/// </summary>
public static class ModServices
{
    private static readonly ConcurrentDictionary<Type, object> Items = new();
    public static void Register<T>(T service) where T : class => Items[typeof(T)] = service;
    public static void Unregister<T>(T service) where T : class { if (Items.TryGetValue(typeof(T), out var cur) && ReferenceEquals(cur, service)) Items.TryRemove(typeof(T), out _); }
    public static T? Get<T>() where T : class => Items.TryGetValue(typeof(T), out var s) ? (T)s : null;
}

/// <summary>What the Task Queue offers the Phone Remote mod. Everything is JSON text, and every call must run on the game's main thread.</summary>
public interface IPhoneBridge
{
    /// <summary>Snapshot of the game and the queue for the phone page.</summary>
    string State();
    /// <summary>Run one command (a JSON object with a "cmd" field). Returns a JSON object: {"ok":bool,"msg":text,"data":any}.</summary>
    string Command(string json);
}
