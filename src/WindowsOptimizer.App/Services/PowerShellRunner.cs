namespace WindowsOptimizer.App.Services;

using System.Diagnostics;
using System.IO;
using System.Text;

/// <summary>Runs PowerShell lines in a hidden powershell.exe. The app must already be elevated for machine-wide changes.</summary>
public static class PowerShellRunner
{
    /// <summary>Stops at the first line that fails. Ok is false on any failure or on timeout.</summary>
    public static async Task<(bool Ok, string Output)> RunAsync(IEnumerable<string> lines, int timeoutSeconds = 120)
    {
        // "$?" is false when a native command exits non-zero or a cmdlet errors, so every line is checked.
        var script = "$ProgressPreference = 'SilentlyContinue'\n" + string.Join("\n", lines.Select(l => $"{l}\nif (-not $?) {{ exit 1 }}"));
        // A script file (not -EncodedCommand): with redirected output, -EncodedCommand reports errors as CLIXML noise.
        var file = Path.Combine(Path.GetTempPath(), $"lagos-{Guid.NewGuid():N}.ps1");
        var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{file}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        try
        {
            await File.WriteAllTextAsync(file, script, new UTF8Encoding(true));
            using var proc = Process.Start(psi)!;
            var stdout = proc.StandardOutput.ReadToEndAsync();
            var stderr = proc.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                await proc.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(true); } catch { /* already gone */ }
                return (false, "Tiempo agotado.");
            }

            var text = ((await stdout) + (await stderr)).Trim();
            return (proc.ExitCode == 0, text);
        }
        catch (Exception ex) { return (false, ex.Message); } // callers only look at Ok, and keep IsBusy if this throws
        finally { try { File.Delete(file); } catch { /* temp file, harmless */ } }
    }
}
