namespace WindowsOptimizer.App.Services;

using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

/// <summary>RAM figures: per-service (own-process services only) and system-wide.</summary>
public static class ServiceMemory
{
    /// <summary>
    /// Working set of each RUNNING service that has its own process.
    /// Services sharing a svchost are skipped: their RAM can't be attributed to one service.
    /// </summary>
    public static Dictionary<string, long> Measure(IEnumerable<string> names)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return result;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, ProcessId, ServiceType FROM Win32_Service WHERE State='Running'");
            foreach (ManagementObject svc in searcher.Get())
            {
                var name = svc["Name"] as string;
                var type = svc["ServiceType"] as string ?? "";
                var pid = Convert.ToInt32(svc["ProcessId"] ?? 0);
                if (name == null || pid == 0 || !wanted.Contains(name) || !type.Contains("Own")) continue;

                try { using var proc = Process.GetProcessById(pid); result[name] = proc.WorkingSet64; }
                catch (Exception) { /* process ended meanwhile */ }
            }
        }
        catch (Exception) { /* WMI unavailable: no figures, UI shows 0 */ }

        return result;
    }

    public static (long Used, long Total) System()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref m)) return (0, 0);
        return ((long)(m.ullTotalPhys - m.ullAvailPhys), (long)m.ullTotalPhys);
    }

    public static string Format(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (1024.0 * 1024):0} MB";

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
