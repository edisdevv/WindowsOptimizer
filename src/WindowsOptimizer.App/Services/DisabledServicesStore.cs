namespace WindowsOptimizer.App.Services;

using System.IO;
using System.Text.Json;
using WindowsOptimizer.Core.Models;

/// <summary>A service this app disabled, with the state needed to turn it back on.</summary>
public sealed record DisabledServiceRecord(
    string Name,
    string DisplayName,
    string Description,
    ServiceStartupType OriginalStartupType,
    ServiceStatus OriginalStatus,
    DateTime DisabledAtUtc,
    long RamBytes = 0); // RAM the service was using when disabled; default keeps older saved files loading

/// <summary>Persists which services the app disabled so each one can be re-enabled later (survives restarts).</summary>
public static class DisabledServicesStore
{
    private static readonly object Gate = new();
    internal static string FilePath { get; set; } = Path.Combine( // tests point it somewhere else
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WindowsOptimizer", "disabled-services.json");

    public static IReadOnlyList<DisabledServiceRecord> Load()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(FilePath)) return Array.Empty<DisabledServiceRecord>();
                return JsonSerializer.Deserialize<List<DisabledServiceRecord>>(File.ReadAllText(FilePath))
                       ?? new List<DisabledServiceRecord>();
            }
            catch (Exception)
            {
                // Corrupt file: treat as empty rather than crash the page.
                return Array.Empty<DisabledServiceRecord>();
            }
        }
    }

    /// <summary>Adds or replaces by name; keeps the ORIGINAL state if the service is already tracked.</summary>
    public static void Add(DisabledServiceRecord record)
    {
        lock (Gate)
        {
            var all = Load().Where(r => !r.Name.Equals(record.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            var previous = Load().FirstOrDefault(r => r.Name.Equals(record.Name, StringComparison.OrdinalIgnoreCase));
            all.Add(previous ?? record);
            Save(all);
        }
    }

    public static void Remove(string name)
    {
        lock (Gate)
        {
            Save(Load().Where(r => !r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList());
        }
    }

    private static void Save(List<DisabledServiceRecord> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, true);
    }
}
