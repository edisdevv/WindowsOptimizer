namespace WindowsOptimizer.App.Services;

using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;

/// <summary>One thing LagOS changed. Undo returns null when it worked, or the reason it failed.</summary>
public sealed record AppliedChange(string Name, Func<Task<string?>> Undo);

/// <summary>Everything LagOS changed and can put back or apply again: services, switches, privacy and startup programs.</summary>
public sealed class AppliedChanges
{
    private const string BuildId = "build";

    private readonly ChangeJournal _journal;
    private readonly RegistryPath _registry;
    private readonly TweakEngine _engine;
    private readonly IServiceManager _services;
    private readonly IPrivacyManager _privacy;
    private readonly IChangeLogManager _changeLog;

    public AppliedChanges(ChangeJournal journal, RegistryPath registry, TweakEngine engine, IServiceManager services, IPrivacyManager privacy, IChangeLogManager changeLog)
    {
        _journal = journal;
        _registry = registry;
        _engine = engine;
        _services = services;
        _privacy = privacy;
        _changeLog = changeLog;
    }

    public IReadOnlyList<AppliedChange> Read()
    {
        var list = DisabledServicesStore.Load().Where(r => StartOf(r.Name) is 4)
            .Select(r => new AppliedChange(r.DisplayName, () => ChangeSafety.RestoreServiceAsync(_services, _changeLog, r))).ToList();

        foreach (var group in _journal.Read().Where(e => e.Key != BuildId).GroupBy(e => Owner(e.Key, e.Value)))
        {
            var name = NameOf(group.Key);
            list.Add(new AppliedChange(name, async () =>
            {
                string? error;
                try { error = await UndoAsync(group.Key, group); }
                catch (Exception ex) { error = ex.Message; }
                await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, name, "Tweak", "Revertido", error == null, error);
                return error;
            }));
        }
        return list;
    }

    private async Task<string?> UndoAsync(object owner, IEnumerable<KeyValuePair<string, ChangeJournal.Entry>> entries)
    {
        if (owner is SystemTweak tweak)
        {
            var (ok, message) = await _engine.RestoreAsync(tweak);
            return ok ? null : message;
        }
        foreach (var (id, entry) in entries)
        {
            var (key, name) = Split(id);
            if (key != "privacy") _registry.Restore(key, name);
            else if (await _privacy.SetPrivacySettingAsync(name, entry.Data == "on") is { Success: false } failure) return failure.Message;
        }
        return null;
    }

    /// <summary>
    /// For the scheduled job. After a big Windows update (new build) it puts back what the update undid, and returns what it did.
    /// On the same build it only notes what the user changed outside LagOS, so the next update leaves that alone.
    /// </summary>
    public async Task<(IReadOnlyCollection<string> Done, IReadOnlyCollection<string> Failed)> ReapplyAsync(int build, Func<Task> beforeChanging)
    {
        var journal = _journal.Read();
        var last = journal.GetValueOrDefault(BuildId)?.Data;
        var updated = last != null && last != build.ToString();
        var done = new HashSet<string>();
        var failed = new HashSet<string>();
        if (updated) await beforeChanging();

        async Task ApplyAsync(string name, Func<Task<string?>> apply)
        {
            string? error;
            try { error = await apply(); }
            catch (Exception ex) { error = ex.Message; }
            if (error == null) done.Add(name); else failed.Add($"{name}: {error}");
        }

        foreach (var rec in DisabledServicesStore.Load())
        {
            if (StartOf(rec.Name) is null or 4) continue; // not installed, or still disabled
            if (!updated) { DisabledServicesStore.Remove(rec.Name); continue; }
            await ApplyAsync(rec.DisplayName, async () =>
            {
                var result = await Task.Run(() => _services.SetStartupTypeAsync(rec.Name, ServiceStartupType.Disabled));
                if (result.Success) await Task.Run(() => _services.StopServiceAsync(rec.Name));
                return result.Success ? null : result.Message;
            });
        }

        foreach (var (id, entry) in journal)
        {
            var (key, name) = Split(id);
            if (key is BuildId or "tweak" or "privacy") continue;
            var current = ChangeJournal.Pack(_registry.Get(key, name));
            if (entry.Now == null)
            {
                // Versions up to 1.2.0 did not write down how they left it
                if (last == null && current != entry) _journal.Put(id, entry with { Now = current });
                continue;
            }
            if (current == entry.Now) continue;
            if (!updated) { _journal.Put(id, entry with { Now = null }); continue; }

            var owner = Owner(id, entry);
            if (owner is string || (owner is SystemTweak t && _engine.UnavailableReason(t) != null)) continue; // startup programs, or not for this Windows
            if (key.Contains(@"\Services\") && StartOf(key.Split('\\')[4]) == null) continue;
            await ApplyAsync(NameOf(owner), () => { _registry.Set(key, name, entry.Now.Unpack()); return Task.FromResult<string?>(null); });
        }

        if (updated)
        {
            // Only a command can change these, and reading them takes seconds: not worth it at every sign-in
            var tweaks = SystemTweaks.Every.Where(t => journal.GetValueOrDefault(t.JournalId)?.Now != null).ToList();
            var states = await _engine.ReadAsync(tweaks);
            foreach (var t in tweaks)
            {
                var on = journal[t.JournalId].Now!.Data == "on";
                if (states[t.Id] == TweakState.Unavailable || on == (states[t.Id] == TweakState.On)) continue;
                await ApplyAsync(t.Title, async () => await _engine.SetAsync(t, on) is { Ok: false } r ? r.Message : null);
            }
            foreach (var p in await _privacy.GetAllPrivacySettingsAsync())
            {
                if (journal.GetValueOrDefault($"privacy|{p.Id}")?.Now is not { } now || p.Availability == PrivacySettingAvailability.NotSupported || p.CurrentValue == (now.Data == "on")) continue;
                await ApplyAsync(p.Name, async () => await _privacy.SetPrivacySettingAsync(p.Id, now.Data == "on") is { Success: false } r ? r.Message : null);
            }
        }

        _journal.Put(BuildId, ChangeJournal.Pack(build.ToString()));
        return (done, failed);
    }

    private object? StartOf(string service) => _registry.Get($@"HKLM\SYSTEM\CurrentControlSet\Services\{service}", "Start");

    private static (string Key, string Name) Split(string id) => id.IndexOf('|') is >= 0 and var i ? (id[..i], id[(i + 1)..]) : (id, "");

    private static string NameOf(object owner) => owner switch
    {
        SystemTweak t => t.Title,
        PrivacySettingDefinition p => p.Name,
        _ => (string)owner,
    };

    /// <summary>The switch or privacy setting an entry belongs to, or the name of a startup program.</summary>
    private static object Owner(string id, ChangeJournal.Entry entry)
    {
        var (key, name) = Split(id);
        bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        if (key == "tweak") return SystemTweaks.Every.FirstOrDefault(t => t.Id == name) ?? (object)name;
        if (key == "privacy") return KnownPrivacySettings.GetDefinition(name) ?? (object)name;

        // Two switches can share a value: it belongs to the one that wrote what is there now
        var tweaks = SystemTweaks.Every.Where(t => t.Registry.Any(v => Same(v.Key, key) && Same(v.Name, name))).ToList();
        return tweaks.FirstOrDefault(t => t.Registry.Any(v => Same(v.Key, key) && Same(v.Name, name) && ChangeJournal.Pack(v.On) == entry.Now))
            ?? tweaks.FirstOrDefault()
            ?? KnownPrivacySettings.Definitions.FirstOrDefault(d => Same(PrivacyManager.KeyOf(d), key) && Same(d.RegistryValueName, name))
            // Store apps keep their switch in ...\<package>\<task>, always called "State"
            ?? (object)(name == "State" ? key.Split('\\')[^2] : name);
    }
}
