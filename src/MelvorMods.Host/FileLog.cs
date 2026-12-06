namespace MelvorMods.Host;

internal sealed class FileLog : IModLog
{
    private static readonly object Gate = new();
    private readonly string _path, _tag;
    public FileLog(string path, string tag) { _path = path; _tag = tag; }
    public void Info(string m) => Write("INFO", m);
    public void Warn(string m) => Write("WARN", m);
    public void Error(string m, Exception? ex = null) => Write("ERROR", ex == null ? m : $"{m}\n{ex}");
    private void Write(string level, string m)
    {
        try { lock (Gate) File.AppendAllText(_path, $"{DateTime.Now:O} [{level}] [{_tag}] {m}\n"); } catch { }
    }
}
