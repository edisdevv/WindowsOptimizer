namespace WindowsOptimizer.App.Services;

using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

/// <summary>A registry value a tweak writes. Key starts with HKCU\, HKLM\ or HKU\. Off = null means "delete the value".</summary>
public sealed record RegValue(string Key, string Name, object On, object? Off = null);

/// <summary>A switch: registry values, PowerShell lines, or both (registry first).</summary>
public sealed record SystemTweak(string Id, string Group, string Title, string Description)
{
    public RegValue[] Registry { get; init; } = Array.Empty<RegValue>();
    public string[] Apply { get; init; } = Array.Empty<string>();
    public string[] Undo { get; init; } = Array.Empty<string>();

    /// <summary>PowerShell expression: $true (on), $false (off) or 'NA' (not possible on this PC).</summary>
    public string? Check { get; init; }

    /// <summary>Shown, and confirmed by the user, before turning it on.</summary>
    public string? Warning { get; init; }
    public string? Note { get; init; }
    public int MinBuild { get; init; }
    public int MaxBuild { get; init; } = int.MaxValue;

    /// <summary>Registry key that must already exist (e.g. a driver), so a missing driver is never invented.</summary>
    public string? RequiresKey { get; init; }

    /// <summary>Only makes sense on PCs that sleep with Modern Standby (S0).</summary>
    public bool ModernStandby { get; init; }

    /// <summary>What the switch writes and runs, for "Mostrar los comandos de cada ajuste".</summary>
    public string Details => string.Join("\n", Registry
        .Select(v => $"{v.Key}\\{v.Name} = {(v.On is byte[] b ? Convert.ToHexString(b) : v.On)}")
        .Concat(Apply)
        .Append(Lang.T(Registry.Length > 0 ? "Al apagarlo: vuelve el valor que tenía el registro" : "Al apagarlo:"))
        .Concat(Undo));
}

public enum TweakState { Off, On, Unavailable }

/// <summary>Registry access by full path. With a root, every hive is redirected under HKCU\root (tests).</summary>
public sealed class RegistryPath
{
    private readonly string? _root;
    public RegistryPath(string? root = null) => _root = root;

    public RegistryKey? Open(string key, bool create = false)
    {
        var (hive, path) = _root != null
            ? (Registry.CurrentUser, $@"{_root}\{key}")
            : (key.StartsWith(@"HKLM\") ? Registry.LocalMachine : key.StartsWith(@"HKU\") ? Registry.Users : Registry.CurrentUser, key[(key.IndexOf('\\') + 1)..]);
        return create ? hive.CreateSubKey(path, true) : hive.OpenSubKey(path);
    }

    public object? Get(string key, string name)
    {
        using var k = Open(key);
        return k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    public void Set(string key, string name, object? value)
    {
        if (value == null)
        {
            if (Get(key, name) == null) return;
            using var del = Open(key, create: true);
            del!.DeleteValue(name, false);
            return;
        }
        using var k = Open(key, create: true);
        k!.SetValue(name, value, value switch
        {
            int => RegistryValueKind.DWord,
            byte[] => RegistryValueKind.Binary,
            _ => RegistryValueKind.String,
        });
    }
}

/// <summary>Reads and switches tweaks. Remembers what each registry value was before, so turning a tweak off puts that back.</summary>
public sealed class TweakEngine
{
    private sealed record Saved(string? Kind, string? Data);

    private readonly RegistryPath _registry;
    private readonly string _stateFile;
    private readonly int _build;
    private readonly bool _modernStandby;

    public TweakEngine() : this(new RegistryPath(), Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsOptimizer", "tweak-originals.json"),
        Environment.OSVersion.Version.Build, UsesModernStandby()) { }

    public TweakEngine(RegistryPath registry, string stateFile, int build, bool modernStandby)
    {
        _registry = registry;
        _stateFile = stateFile;
        _build = build;
        _modernStandby = modernStandby;
    }

    [DllImport("powrprof.dll")]
    private static extern bool GetPwrCapabilities(byte[] capabilities);

    private static bool UsesModernStandby()
    {
        var caps = new byte[128]; // SYSTEM_POWER_CAPABILITIES is 76 bytes; AoAc is the one at 20
        return GetPwrCapabilities(caps) && caps[20] != 0;
    }

    public string? UnavailableReason(SystemTweak t) =>
        _build < t.MinBuild ? (t.MinBuild >= 26100 ? "Solo en Windows 11 24H2 o posterior." : "Solo en Windows 11.")
        : _build > t.MaxBuild ? "Solo en Windows 10."
        : t.RequiresKey != null && !KeyExists(t.RequiresKey) ? "No está instalado en este equipo."
        // Forcing S3 makes Windows report no Modern Standby, so a switch that is already on must stay available.
        : t.ModernStandby && !_modernStandby && !t.Registry.All(IsSet) ? "Este equipo no usa la suspensión moderna (S0)."
        : null;

    private bool KeyExists(string key) { using var k = _registry.Open(key); return k != null; }

    public async Task<Dictionary<string, TweakState>> ReadAsync(IEnumerable<SystemTweak> tweaks)
    {
        var result = new Dictionary<string, TweakState>();
        var scripts = new List<SystemTweak>();
        foreach (var t in tweaks)
        {
            if (UnavailableReason(t) != null) result[t.Id] = TweakState.Unavailable;
            else if (!t.Registry.All(IsSet)) result[t.Id] = TweakState.Off;
            else if (t.Check == null) result[t.Id] = TweakState.On;
            else scripts.Add(t);
        }

        // Listing features, tasks or adapters takes seconds, so each list is read once, in its own process, in parallel.
        var batches = scripts.GroupBy(t => t.Check!.Contains("$features") ? SystemTweaks.FeaturesPrelude
            : t.Check.Contains("$tasks") ? SystemTweaks.TasksPrelude
            : t.Check.Contains("$dns") ? SystemTweaks.NetworkPrelude : "").Select(g => RunChecksAsync(g.ToList(), g.Key));
        foreach (var batch in await Task.WhenAll(batches))
            foreach (var (id, state) in batch) result[id] = state;
        return result;
    }

    private static async Task<Dictionary<string, TweakState>> RunChecksAsync(List<SystemTweak> tweaks, string prelude)
    {
        var lines = new List<string> { prelude };
        lines.AddRange(tweaks.Select(t => $"$r = try {{ & {{ {t.Check} }} }} catch {{ $false }}; Write-Output \"{t.Id}=$r\""));
        var (_, output) = await PowerShellRunner.RunAsync(lines);

        var found = output.Split('\n').Select(l => l.Trim().Split('=', 2)).Where(p => p.Length == 2)
            .GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.Last()[1]);
        return tweaks.ToDictionary(t => t.Id, t => found.GetValueOrDefault(t.Id) switch
        {
            "True" => TweakState.On,
            "NA" => TweakState.Unavailable,
            _ => TweakState.Off,
        });
    }

    private bool IsSet(RegValue v) => Same(_registry.Get(v.Key, v.Name), v.On);

    private static bool Same(object? a, object? b) =>
        a is byte[] x && b is byte[] y ? x.SequenceEqual(y) : a?.ToString() == b?.ToString();

    /// <summary>Switches the tweak and re-reads it: Ok means Windows really is in the requested state.</summary>
    public async Task<(bool Ok, string Message)> SetAsync(SystemTweak t, bool on)
    {
        var written = new List<RegValue>();
        var result = await SwitchAsync(t, on, written);
        if (!result.Ok) Revert(written); // the switch shows off, so the registry must not stay changed
        return result;
    }

    private void Revert(List<RegValue> written)
    {
        if (written.Count == 0) return;
        try
        {
            var saved = LoadSaved();
            foreach (var v in written)
            {
                var id = $"{v.Key}|{v.Name}";
                if (!saved.TryGetValue(id, out var old)) continue;
                try
                {
                    if (!Same(_registry.Get(v.Key, v.Name), Unpack(old))) _registry.Set(v.Key, v.Name, Unpack(old));
                    saved.Remove(id);
                }
                catch (Exception) { /* stays saved, so turning it off can still restore it */ }
            }
            Save(saved);
        }
        catch (Exception) { /* the original error is the one to report */ }
    }

    private async Task<(bool Ok, string Message)> SwitchAsync(SystemTweak t, bool on, List<RegValue> written)
    {
        if (UnavailableReason(t) is { } reason) return (false, reason);
        try
        {
            var saved = LoadSaved();
            var alreadyOn = t.Registry.All(IsSet);
            foreach (var v in t.Registry)
            {
                var id = $"{v.Key}|{v.Name}";
                if (on)
                {
                    if (alreadyOn) continue;
                    if (saved.TryAdd(id, Pack(_registry.Get(v.Key, v.Name)))) Save(saved); // before writing, so a crash cannot lose it
                    written.Add(v);
                    _registry.Set(v.Key, v.Name, v.On);
                }
                else
                {
                    _registry.Set(v.Key, v.Name, saved.TryGetValue(id, out var old) ? Unpack(old) : v.Off);
                    if (saved.Remove(id)) Save(saved);
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return (false, "Windows no permite escribir en el registro. Abre LagOS como administrador; si ya lo está, prueba a desactivar UCPD (grupo Sistema y energía) y reinicia.");
        }
        catch (Exception ex) { return (false, ex.Message); }

        var lines = on ? t.Apply : t.Undo;
        if (lines.Length > 0)
        {
            // Windows features and winget downloads can take many minutes.
            var (ok, output) = await PowerShellRunner.RunAsync(lines.Prepend("$ErrorActionPreference = 'Stop'"), 1800);
            if (!ok) return (false, output.Length > 0 ? output.Split('\n')[0].Trim() : "El comando falló.");
        }

        var now = (await ReadAsync(new[] { t }))[t.Id];
        return on == (now == TweakState.On) ? (true, "") : (false, "El comando terminó, pero Windows no aplicó el cambio.");
    }

    private Dictionary<string, Saved> LoadSaved()
    {
        if (!File.Exists(_stateFile)) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(_stateFile)) ?? new(); }
        catch (JsonException)
        {
            File.Move(_stateFile, _stateFile + ".bad", true); // otherwise every switch fails for good
            return new();
        }
    }

    private void Save(Dictionary<string, Saved> saved)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_stateFile)!);
        var tmp = _stateFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(saved));
        File.Move(tmp, _stateFile, true);
    }

    private static Saved Pack(object? v) => v switch
    {
        null => new Saved(null, null),
        int i => new Saved("dword", i.ToString()),
        byte[] b => new Saved("binary", Convert.ToBase64String(b)),
        _ => new Saved("string", v.ToString()),
    };

    private static object? Unpack(Saved s) => s.Kind switch
    {
        null => null,
        "dword" => int.Parse(s.Data!),
        "binary" => Convert.FromBase64String(s.Data!),
        _ => s.Data,
    };
}
