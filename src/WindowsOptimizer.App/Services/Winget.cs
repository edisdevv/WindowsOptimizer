namespace WindowsOptimizer.App.Services;

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

public sealed record PackageUpdate(string Name, string Id, string Current, string Available);

public static class Winget
{
    /// <summary>Ids go into a command line, so nothing but what winget ids are made of.</summary>
    public static bool IsValidId(string id) => Regex.IsMatch(id, @"^[\w.+\-]+$");

    public static async Task<IReadOnlyList<PackageUpdate>> UpdatesAsync()
    {
        var psi = new ProcessStartInfo("winget.exe", "upgrade --accept-source-agreements --disable-interactivity")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
        };
        using var process = Process.Start(psi)!;
        var output = process.StandardOutput.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Tiempo agotado."); }

        var text = await output;
        var list = Parse(text);
        // An error must not read as "everything is up to date"
        if (list.Count == 0 && process.ExitCode != 0) throw new InvalidOperationException(text.Trim());
        return list;
    }

    /// <summary>winget only prints a table. Its headers are translated, so the columns are found by position.</summary>
    public static IReadOnlyList<PackageUpdate> Parse(string output)
    {
        // Anything before a lone CR is the progress spinner
        var lines = output.Replace("\r\n", "\n").Split('\n').Select(l => l[(l.LastIndexOf('\r') + 1)..]).ToList();
        var rule = lines.FindIndex(l => l.Length > 10 && l.All(c => c == '-'));
        var list = new List<PackageUpdate>();
        if (rule < 1) return list;

        var at = Regex.Matches(lines[rule - 1], @"\S+").Select(m => m.Index).ToArray();
        if (at.Length < 4) return list;
        foreach (var line in lines.Skip(rule + 1))
        {
            if (line.Length <= at[3]) break; // the summary line, or the end
            string Column(int i) => line[at[i]..(i + 1 < at.Length ? Math.Min(at[i + 1], line.Length) : line.Length)].Trim();
            var id = Column(1);
            if (IsValidId(id)) list.Add(new PackageUpdate(Column(0), id, Column(2), Column(3))); // a cut-off id ("…") cannot be updated
        }
        return list;
    }
}
