using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace PhoneRemote;

/// <summary>HTTPS on the Tailscale address: Tailscale issues a real certificate for this computer's name (name.tailnet.ts.net), which phones trust. That is what the app needs for alerts and the offline shell.</summary>
internal static class TailscaleCert
{
    public sealed record Result(X509Certificate2? Cert, string Host, string? Error);

    private static string? FindCli()
    {
        string[] candidates = OperatingSystem.IsMacOS() ? new[] { "/Applications/Tailscale.app/Contents/MacOS/Tailscale", "/opt/homebrew/bin/tailscale", "/usr/local/bin/tailscale" }
            : OperatingSystem.IsWindows() ? new[] { @"C:\Program Files\Tailscale\tailscale.exe", @"C:\Program Files (x86)\Tailscale\tailscale.exe" }
            : new[] { "/usr/bin/tailscale", "/usr/local/bin/tailscale", "/usr/sbin/tailscale" };
        return candidates.FirstOrDefault(File.Exists) ?? "tailscale";
    }

    private static (int Code, string Output) Run(string file, string[] args, string? cwd, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            if (cwd != null) psi.WorkingDirectory = cwd;
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var err = p.StandardError.ReadToEndAsync(); var outp = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } return (-1, "timed out"); }
            return (p.ExitCode, (outp.Result + "\n" + err.Result).Trim());
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }

    /// <summary>This computer's Tailscale name, e.g. "my-pc.tailnet-1234.ts.net", or null.</summary>
    public static string? HostName()
    {
        var (code, outp) = Run(FindCli()!, new[] { "status", "--json" }, null, 8000);
        if (code != 0) return null;
        try
        {
            int i = outp.IndexOf('{'); using var d = JsonDocument.Parse(outp[i..]);
            var n = d.RootElement.GetProperty("Self").GetProperty("DNSName").GetString();
            return string.IsNullOrEmpty(n) ? null : n.TrimEnd('.');
        }
        catch { return null; }
    }

    /// <summary>Get (or renew) the certificate. Slow the first time: call it from a background thread.</summary>
    public static Result Get(string dataDir)
    {
        string? host = HostName();
        if (host == null) return new(null, "", "Tailscale is not running or not installed on this computer.");
        string dir = Path.Combine(dataDir, "tls"); Directory.CreateDirectory(dir);
        string crt = Path.Combine(dir, host + ".crt"), key = Path.Combine(dir, host + ".key");
        X509Certificate2? cert = Load(crt, key);
        if (cert != null && cert.NotAfter > DateTime.Now.AddDays(14)) return new(cert, host, null);
        // plain file names: the App Store build of Tailscale on a Mac runs its command-line tool in a sandbox that ignores directories and writes into its own container, so look there too
        var (code, outp) = Run(FindCli()!, new[] { "cert", "--cert-file", host + ".crt", "--key-file", host + ".key", host }, dir, 60000);
        if (code == 0)
            foreach (var name in new[] { host + ".crt", host + ".key" })
            {
                string want = Path.Combine(dir, name);
                if (File.Exists(want) && File.GetLastWriteTimeUtc(want) > DateTime.UtcNow.AddMinutes(-2)) continue;
                string box = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Containers", "io.tailscale.ipn.macos", "Data", name);
                if (OperatingSystem.IsMacOS() && File.Exists(box)) { try { File.Move(box, want, true); } catch { } }
            }
        if (code == 0 && !OperatingSystem.IsWindows() && File.Exists(key)) { try { File.SetUnixFileMode(key, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { } }
        if (code != 0 || !File.Exists(crt) || !File.Exists(key))
        {
            cert?.Dispose();
            string why = outp.Contains("does not support getting TLS certs", StringComparison.OrdinalIgnoreCase) ? "Turn on HTTPS certificates for your tailnet in the Tailscale admin console (DNS page), then restart the server."
                : outp.Contains("permission", StringComparison.OrdinalIgnoreCase) || outp.Contains("access denied", StringComparison.OrdinalIgnoreCase) ? "Tailscale refused the request. On Linux run once: sudo tailscale set --operator=$USER"
                : "Could not get a certificate from Tailscale: " + (outp.Length > 160 ? outp[..160] : outp);
            return new(null, host, why);
        }
        cert = Load(crt, key);
        return cert == null ? new(null, host, "The certificate from Tailscale could not be read.") : new(cert, host, null);
    }

    private static X509Certificate2? Load(string crt, string key)
    {
        try
        {
            if (!File.Exists(crt) || !File.Exists(key)) return null;
            using var pem = X509Certificate2.CreateFromPemFile(crt, key);
            return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);   // a copy the TLS stack can use on every platform
        }
        catch { return null; }
    }
}
