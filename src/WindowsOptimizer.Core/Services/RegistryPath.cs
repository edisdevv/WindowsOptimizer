namespace WindowsOptimizer.Core.Services;

using Microsoft.Win32;

/// <summary>Registry access by full path. With a root, every hive is redirected under HKCU\root (tests). With a journal, every change can be undone.</summary>
public sealed class RegistryPath
{
    private readonly string? _root;
    private readonly ChangeJournal? _journal;

    public RegistryPath(string? root = null, ChangeJournal? journal = null)
    {
        _root = root;
        _journal = journal;
    }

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

    /// <summary>Null deletes the value.</summary>
    public void Set(string key, string name, object? value)
    {
        var old = Get(key, name);
        if (ChangeJournal.Same(old, value)) return;

        var previous = _journal?.Start($"{key}|{name}", old, value);
        var worked = false;
        try
        {
            using var k = Open(key, create: true);
            if (value == null) k!.DeleteValue(name, false);
            else k!.SetValue(name, value, value switch
            {
                int => RegistryValueKind.DWord,
                byte[] => RegistryValueKind.Binary,
                _ => RegistryValueKind.String,
            });
            worked = true;
        }
        finally { _journal?.End($"{key}|{name}", previous, worked); }
    }

    /// <summary>Puts back the value from before LagOS. False when LagOS did not change it.</summary>
    public bool Restore(string key, string name)
    {
        if (_journal?.Find($"{key}|{name}") is not { } entry) return false;
        // A key that is gone belonged to something uninstalled since: half of it must not come back
        using (var k = Open(key))
            if (k != null) Set(key, name, entry.Unpack());
        _journal.Put($"{key}|{name}", null);
        return true;
    }
}
