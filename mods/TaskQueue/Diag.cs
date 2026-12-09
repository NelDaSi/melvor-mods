using MelvorMods;

namespace TaskQueue;

/// <summary>
/// Where the mod reports errors it chooses to carry on from (a stop that fails, a file that cannot be written).
/// Each place logs its first failure at once, then at most one line a minute with how many it missed,
/// so a problem inside the 15-times-a-second safety checks cannot flood loader.log.
/// </summary>
internal static class Diag
{
    private const long QuietMs = 60_000;
    private static readonly Dictionary<string, (long Last, int Missed)> Seen = new();
    private static IModLog? _log;

    public static void Init(IModLog log) => _log = log;

    /// <summary>Record an exception the caller is deliberately ignoring. <paramref name="where"/> names the place, e.g. "Runner.Stop".</summary>
    public static void Swallowed(string where, Exception ex)
    {
        var log = _log; if (log == null) return;
        long now = Environment.TickCount64; int missed = 0;
        lock (Seen)
        {
            if (Seen.TryGetValue(where, out var s))
            {
                if (now - s.Last < QuietMs) { Seen[where] = (s.Last, s.Missed + 1); return; }
                missed = s.Missed;
            }
            Seen[where] = (now, 0);
        }
        log.Warn($"{where}: {ex.GetType().Name}: {ex.Message}" + (missed > 0 ? $" ({missed} more since the last line)" : ""));
    }
}
