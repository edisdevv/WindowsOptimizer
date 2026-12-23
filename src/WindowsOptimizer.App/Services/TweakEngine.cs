namespace WindowsOptimizer.App.Services;

using System.Runtime.InteropServices;
using WindowsOptimizer.Core.Services;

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

    /// <summary>Switches with the same slot replace each other: DNS servers, power plans.</summary>
    public string? Slot { get; init; }

    public string JournalId => $"tweak|{Id}";

    /// <summary>What the switch writes and runs, for "Mostrar los comandos de cada ajuste".</summary>
    public string Details => string.Join("\n", Registry
        .Select(v => $"{v.Key}\\{v.Name} = {(v.On is byte[] b ? Convert.ToHexString(b) : v.On)}")
        .Concat(Apply)
        .Append(Lang.T(Registry.Length > 0 ? "Al apagarlo: vuelve el valor que tenía el registro" : "Al apagarlo:"))
        .Concat(Undo));
}

public enum TweakState { Off, On, Unavailable }

/// <summary>Reads and switches tweaks. The journal knows what each thing was before, so turning a tweak off puts that back.</summary>
public sealed class TweakEngine
{
    private readonly RegistryPath _registry;
    private readonly ChangeJournal _journal;
    private readonly int _build;
    private readonly bool _modernStandby;

    public TweakEngine(RegistryPath registry, ChangeJournal journal) : this(registry, journal, Environment.OSVersion.Version.Build, UsesModernStandby()) { }

    public TweakEngine(RegistryPath registry, ChangeJournal journal, int build, bool modernStandby)
    {
        _registry = registry;
        _journal = journal;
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

    private bool IsSet(RegValue v) => ChangeJournal.Same(_registry.Get(v.Key, v.Name), v.On);

    /// <summary>LagOS changed something of it and has not put it back.</summary>
    public bool IsChanged(SystemTweak t)
    {
        var journal = _journal.Read();
        return journal.ContainsKey(t.JournalId) || t.Registry.Any(v => journal.ContainsKey($"{v.Key}|{v.Name}"));
    }

    /// <summary>Switches the tweak and re-reads it: Ok means Windows really is in the requested state.</summary>
    public async Task<(bool Ok, string Message)> SetAsync(SystemTweak t, bool on)
    {
        if (UnavailableReason(t) is { } reason) return (false, reason);
        var before = t.Registry.Select(v => (v.Key, v.Name, Value: _registry.Get(v.Key, v.Name))).ToList();
        var lines = on ? t.Apply : t.Undo;
        var previous = lines.Length > 0 ? _journal.Start(t.JournalId, on ? "off" : "on", on ? "on" : "off") : null;

        var result = await SwitchAsync(t, on, lines, previous != null);

        if (lines.Length > 0) _journal.End(t.JournalId, previous, result.Ok);
        if (!result.Ok)
        {
            // The switch keeps its old state, so the registry must not stay changed
            foreach (var (key, name, value) in before)
                try { _registry.Set(key, name, value); }
                catch (Exception) { /* still in the journal, so it can be undone later; the first error is the one to report */ }
        }
        else if (on && t.Slot != null)
        {
            foreach (var other in SystemTweaks.Every.Where(o => o.Slot == t.Slot && o.Id != t.Id)) _journal.Put(other.JournalId, null);
        }
        return result;
    }

    /// <summary>Puts the tweak back as it was before LagOS.</summary>
    public async Task<(bool Ok, string Message)> RestoreAsync(SystemTweak t)
    {
        if (_journal.Find(t.JournalId) is { } entry)
        {
            var on = entry.Data == "on";
            var now = (await ReadAsync(new[] { t }))[t.Id];
            var already = now == TweakState.Unavailable || on == (now == TweakState.On);
            if (already && t.Slot != null) // the user chose another DNS or plan after LagOS: that one stays
            {
                using var saved = _registry.Open(@"HKCU\Software\LagOS", create: true);
                saved!.DeleteValue("PlanBefore", false);
                saved.DeleteSubKeyTree("Dns", false);
            }
            else if (now != TweakState.Unavailable)
            {
                // Runs even when it reads as already back: a switch with several parts can be half undone
                var result = await SetAsync(t, on);
                if (!result.Ok && !already) return result;
            }
            _journal.Put(t.JournalId, null);
        }
        try { foreach (var v in t.Registry) _registry.Restore(v.Key, v.Name); }
        catch (Exception ex) { return (false, ex.Message); }
        return (true, "");
    }

    private async Task<(bool Ok, string Message)> SwitchAsync(SystemTweak t, bool on, string[] lines, bool ours)
    {
        try
        {
            if (on) foreach (var v in t.Registry) _registry.Set(v.Key, v.Name, v.On);
            // What was already on before LagOS stays. If all of it was, turning it off means going to the Windows default.
            else if (t.Registry.Count(v => _registry.Restore(v.Key, v.Name)) == 0 && (!ours || t.Check == null))
                foreach (var v in t.Registry) _registry.Set(v.Key, v.Name, v.Off);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return (false, "Windows no permite escribir en el registro. Abre LagOS como administrador; si ya lo está, prueba a desactivar UCPD (grupo Sistema y energía) y reinicia.");
        }
        catch (Exception ex) { return (false, ex.Message); }

        if (lines.Length > 0)
        {
            // Windows features and winget downloads can take many minutes.
            var (ok, output) = await PowerShellRunner.RunAsync(lines.Prepend("$ErrorActionPreference = 'Stop'"), 1800);
            if (!ok) return (false, output.Length > 0 ? output.Split('\n')[0].Trim() : "El comando falló.");
            if (!on && t.Slot != null) return (true, ""); // it went back to what there was before, which can be the same server or plan
        }

        var now = (await ReadAsync(new[] { t }))[t.Id];
        return on == (now == TweakState.On) ? (true, "") : (false, "El comando terminó, pero Windows no aplicó el cambio.");
    }
}
