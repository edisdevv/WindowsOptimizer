namespace WindowsOptimizer.App.Services;

using System.IO;
using System.Management;
using System.Runtime.InteropServices;

public sealed record HardwareNames(string Cpu, string CpuDetail, string Gpu, string GpuDetail, string Ram, string Disk);

public sealed record DriveUsage(string Letter, long Used, long Total)
{
    public double Percent => Total > 0 ? (double)Used / Total * 100 : 0;
}

/// <summary>Reads live load and hardware names. All reads are best-effort: a missing source returns null/blank.</summary>
public sealed class SystemMonitor
{
    private ulong _lastIdle, _lastTotal;

    /// <summary>% CPU use since the previous call (first call returns null).</summary>
    public double? ReadCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        ulong i = (ulong)idle, total = (ulong)kernel + (ulong)user; // kernel time already includes idle time
        var di = i - _lastIdle; var dt = total - _lastTotal;
        var first = _lastTotal == 0;
        _lastIdle = i; _lastTotal = total;
        return first || dt == 0 ? null : Math.Clamp((1.0 - (double)di / dt) * 100, 0, 100);
    }

    /// <summary>Same method Task Manager uses: busiest GPU engine type, summed over processes.</summary>
    public double? ReadGpu()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine");
            var perType = new Dictionary<string, double>();
            foreach (ManagementObject o in s.Get())
            {
                var name = o["Name"] as string ?? "";
                var idx = name.LastIndexOf("engtype_", StringComparison.Ordinal);
                if (idx < 0) continue;
                var type = name[(idx + 8)..];
                perType[type] = perType.GetValueOrDefault(type) + Convert.ToDouble(o["UtilizationPercentage"] ?? 0);
            }
            return perType.Count == 0 ? null : Math.Clamp(perType.Values.Max(), 0, 100);
        }
        catch (Exception) { return null; }
    }

    public (double Percent, long Used, long Total) ReadRam()
    {
        var (used, total) = ServiceMemory.System();
        return (total > 0 ? (double)used / total * 100 : 0, used, total);
    }

    public IReadOnlyList<DriveUsage> ReadDrives() =>
        DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => new DriveUsage(d.Name.TrimEnd('\\'), d.TotalSize - d.AvailableFreeSpace, d.TotalSize)).ToList();

    public HardwareNames ReadNames()
    {
        string First(string query, string prop, string fallback)
        {
            try
            {
                using var s = new ManagementObjectSearcher(query);
                foreach (ManagementObject o in s.Get())
                    if (o[prop] is string v && !string.IsNullOrWhiteSpace(v)) return Regex(v);
            }
            catch (Exception) { }
            return fallback;
        }

        var cpu = First("SELECT Name FROM Win32_Processor", "Name", "Procesador");
        var detail = "";
        try
        {
            using var s = new ManagementObjectSearcher("SELECT NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor");
            foreach (ManagementObject o in s.Get())
            {
                detail = $"{o["NumberOfCores"]} núcleos · {o["NumberOfLogicalProcessors"]} hilos · {Convert.ToDouble(o["MaxClockSpeed"] ?? 0) / 1000:0.0#} GHz";
                break;
            }
        }
        catch (Exception) { }

        // Prefer a discrete adapter over integrated/virtual ones when several exist
        var gpu = "Tarjeta gráfica";
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            var names = s.Get().Cast<ManagementObject>().Select(o => o["Name"] as string).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => Regex(n!)).ToList();
            gpu = names.FirstOrDefault(n => n.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || n.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
                  ?? names.FirstOrDefault() ?? gpu;
        }
        catch (Exception) { }

        var ram = "Memoria RAM";
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Manufacturer, Speed, Capacity FROM Win32_PhysicalMemory");
            var sticks = s.Get().Cast<ManagementObject>().ToList();
            if (sticks.Count > 0)
            {
                var speed = sticks[0]["Speed"];
                var maker = (sticks[0]["Manufacturer"] as string)?.Trim();
                ram = $"{sticks.Count} módulo(s)" + (speed != null ? $" · {speed} MHz" : "") + (!string.IsNullOrEmpty(maker) && maker != "Unknown" ? $" · {maker}" : "");
            }
        }
        catch (Exception) { }

        return new HardwareNames(cpu, detail, gpu, "", ram, First("SELECT Model FROM Win32_DiskDrive", "Model", "Disco"));
    }

    private static string Regex(string s) => System.Text.RegularExpressions.Regex.Replace(s.Trim(), @"\s+", " ");

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
}
