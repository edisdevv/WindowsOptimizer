namespace WindowsOptimizer.Core.Services;

using System.Text.Json;

/// <summary>
/// What LagOS changed: how each thing was before the first change, and how LagOS left it.
/// Ids: "HKLM\key|value" for registry values, "tweak|id" and "privacy|id" for what only a command can change ("on"/"off").
/// </summary>
public sealed class ChangeJournal
{
    /// <summary>The original, plus Now: how LagOS left it. Now is null when it must not be put back after a Windows update.</summary>
    public sealed record Entry(string? Kind, string? Data, Entry? Now = null)
    {
        public object? Unpack() => Kind switch
        {
            null => null,
            "dword" => int.Parse(Data!),
            "binary" => Convert.FromBase64String(Data!),
            _ => Data,
        };
    }

    private readonly string _file;

    public ChangeJournal(string? file = null) => _file = file ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsOptimizer", "tweak-originals.json");

    public static Entry Pack(object? value) => value switch
    {
        null => new Entry(null, null),
        int i => new Entry("dword", i.ToString()),
        byte[] b => new Entry("binary", Convert.ToBase64String(b)),
        _ => new Entry("string", value.ToString()),
    };

    public static bool Same(object? a, object? b) => Pack(a) == Pack(b);

    public Dictionary<string, Entry> Read() => Locked(Load);

    public Entry? Find(string id) => Read().GetValueOrDefault(id);

    /// <summary>Writes an entry as it is. Null forgets it.</summary>
    public void Put(string id, Entry? entry) => Locked(() =>
    {
        var all = Load();
        if (entry != null) all[id] = entry;
        else if (!all.Remove(id)) return false;
        return Save(all);
    });

    /// <summary>Call before changing something, so a crash cannot lose the original. Returns the entry it had, for <see cref="End"/>.</summary>
    public Entry? Start(string id, object? before, object? now) => Locked(() =>
    {
        var all = Load();
        var previous = all.GetValueOrDefault(id);
        all[id] = (previous ?? Pack(before)) with { Now = Pack(now) };
        Save(all);
        return previous;
    });

    /// <summary>Call after the change. What is back as it was is forgotten; what failed keeps the entry it had.</summary>
    public void End(string id, Entry? previous, bool worked)
    {
        if (!worked) Put(id, previous);
        else if (Find(id) is { Now: { } now } entry && now == entry with { Now = null }) Put(id, null);
    }

    private static T Locked<T>(Func<T> work)
    {
        using var mutex = new Mutex(false, @"Local\LagOSJournal"); // the sign-in task can run while the app is open
        try { mutex.WaitOne(); }
        catch (AbandonedMutexException) { /* the other process ended; its last save was complete */ }
        try { return work(); }
        finally { mutex.ReleaseMutex(); }
    }

    private Dictionary<string, Entry> Load()
    {
        // Registry paths: the same value can be written with another case elsewhere in the code
        var all = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(_file)) return all;
        try
        {
            foreach (var (id, entry) in JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_file)) ?? new())
                if (entry != null) all.TryAdd(id, entry);
        }
        catch (JsonException)
        {
            File.Move(_file, _file + ".bad", true); // otherwise every switch fails for good
        }
        return all;
    }

    private bool Save(Dictionary<string, Entry> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(all));
        File.Move(tmp, _file, true);
        return true;
    }
}
