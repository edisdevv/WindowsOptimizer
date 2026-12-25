namespace WindowsOptimizer.App.Services;

using System.Text.RegularExpressions;

public sealed record DriverPackage(string Published, string Inf, string Provider, string Class, Version Version, string Date);

/// <summary>Backup and clean-up of third party drivers, with the tools Windows already has. Needs administrator.</summary>
public static class Drivers
{
    public static async Task ExportAsync(string folder)
    {
        var target = $"'{folder.Replace("'", "''")}'";
        var (ok, output) = await PowerShellRunner.RunAsync(new[]
        {
            $"$null = New-Item -ItemType Directory -Force -Path {target}",
            $"pnputil.exe /export-driver * {target}",
        }, 1800);
        if (!ok) throw new InvalidOperationException(output);
    }

    public static async Task<IReadOnlyList<DriverPackage>> ReadAsync()
    {
        var (ok, output) = await PowerShellRunner.RunAsync(new[]
        {
            "$ErrorActionPreference = 'Stop'",
            "Get-WindowsDriver -Online | ForEach-Object { \"$($_.Driver)|$(Split-Path $_.OriginalFileName -Leaf)|$($_.ProviderName)|$($_.ClassName)|$($_.Version)|$($_.Date.ToString('yyyy-MM-dd'))\" }",
        }, 600);
        if (!ok) throw new InvalidOperationException(output);
        return Parse(output);
    }

    public static IReadOnlyList<DriverPackage> Parse(string output) => output.Split('\n').Select(l => l.Trim().Split('|'))
        .Where(p => p.Length == 6 && Regex.IsMatch(p[0], @"^oem\d+\.inf$", RegexOptions.IgnoreCase) && Version.TryParse(p[4], out _))
        .Select(p => new DriverPackage(p[0], p[1], p[2], p[3], Version.Parse(p[4]), p[5])).ToList();

    /// <summary>Every copy of a driver except its highest version.</summary>
    public static IReadOnlyList<DriverPackage> Old(IEnumerable<DriverPackage> all) => all
        .GroupBy(d => $"{d.Inf}|{d.Provider}|{d.Class}", StringComparer.OrdinalIgnoreCase)
        .SelectMany(g => g.OrderByDescending(d => d.Version).ThenByDescending(d => d.Date).Skip(1)).ToList();

    /// <summary>Returns how many were deleted. Without /force Windows keeps any driver that a device is using.</summary>
    public static async Task<int> DeleteAsync(IReadOnlyList<DriverPackage> drivers)
    {
        var (_, output) = await PowerShellRunner.RunAsync(drivers.Select(d =>
            $"$null = pnputil.exe /delete-driver {d.Published}; Write-Output \"deleted=$LASTEXITCODE\"; $null = 0"), 900);
        return output.Split('\n').Count(l => l.Trim() is "deleted=0" or "deleted=3010"); // 3010: done, restart pending
    }
}
