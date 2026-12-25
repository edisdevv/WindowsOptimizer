namespace WindowsOptimizer.App.Services;

/// <summary>What Windows reports about one physical disk. Null when the disk does not tell.</summary>
public sealed record DiskReport(string Name, string Kind, string Health, long Size, int? Temperature, int? Wear, long? Hours)
{
    public bool IsHealthy => Health == "Healthy";
    public string Title => $"{Name} · {Kind}";
    public string State => Health switch { "Healthy" => "En buen estado", "Warning" => "Atención: haz copia de tus archivos", "Unhealthy" => "Fallando: haz copia ya", _ => "No disponible" };
    public string Detail => $"Temperatura: {(Temperature is { } t ? $"{t} °C" : "No disponible")}\n" +
                            $"Desgaste: {(Wear is { } w ? $"{w}%" : "No disponible")}\n" +
                            $"Horas encendido: {(Hours is { } h ? h.ToString() : "No disponible")}";
}

public static class DiskHealth
{
    private const string Script =
        "Get-PhysicalDisk | ForEach-Object { $c = $_ | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue; " +
        "\"$($_.FriendlyName)|$($_.MediaType)|$($_.HealthStatus)|$($_.Size)|$($c.Temperature)|$($c.Wear)|$($c.PowerOnHours)\" }; $null = 0";

    /// <summary>Temperature, wear and hours need administrator rights.</summary>
    public static async Task<IReadOnlyList<DiskReport>> ReadAsync()
    {
        var (ok, output) = await PowerShellRunner.RunAsync(new[] { "$ErrorActionPreference = 'Stop'", Script });
        if (!ok) throw new InvalidOperationException(output);
        return Parse(output);
    }

    public static IReadOnlyList<DiskReport> Parse(string output) => output.Split('\n').Select(l => l.Trim().Split('|')).Where(p => p.Length == 7).Select(p =>
    {
        long? Number(string s) => long.TryParse(s, out var n) ? n : null;
        var temperature = Number(p[4]) is > 0 and var t ? (int?)t : null;
        var hours = Number(p[6]) is > 0 and var h ? (long?)h : null;
        // Disks that report nothing else answer 0 wear too, which would look like a new disk
        var wear = temperature != null || hours != null ? (int?)Number(p[5]) : null;
        return new DiskReport(p[0], p[1] is "SSD" or "HDD" ? p[1] : "Disco", p[2], Number(p[3]) ?? 0, temperature, wear, hours);
    }).ToList();
}
