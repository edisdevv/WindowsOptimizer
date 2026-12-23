namespace WindowsOptimizer.App.Services;

using System.IO;
using WindowsOptimizer.Core.Services;

/// <summary>A program that starts with Windows. StateKey/StateName is where Windows keeps its on/off switch.</summary>
public sealed record StartupEntry(string Name, string Command, string Source, string StateKey, string StateName, bool IsStoreApp, bool Enabled);

/// <summary>Uses the same switches as Task Manager, so nothing is deleted and both always agree.</summary>
public sealed class StartupManager
{
    private const string Cur = @"Software\Microsoft\Windows\CurrentVersion";
    private const string Approved = Cur + @"\Explorer\StartupApproved";
    private const string StoreApps = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
    private const int StoreDisabledByUser = 1, StoreEnabled = 2;

    private readonly RegistryPath _registry;
    private readonly string _userFolder, _commonFolder;

    public StartupManager(RegistryPath registry) : this(registry,
        Environment.GetFolderPath(Environment.SpecialFolder.Startup),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)) { }

    public StartupManager(RegistryPath registry, string userFolder, string commonFolder)
    {
        _registry = registry;
        _userFolder = userFolder;
        _commonFolder = commonFolder;
    }

    public IReadOnlyList<StartupEntry> GetEntries()
    {
        var list = new List<StartupEntry>();
        ReadRun(list, $@"HKCU\{Cur}\Run", $@"HKCU\{Approved}\Run", "Tu usuario");
        ReadRun(list, $@"HKLM\{Cur}\Run", $@"HKLM\{Approved}\Run", "Todos los usuarios");
        ReadRun(list, @"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", $@"HKLM\{Approved}\Run32", "Todos los usuarios");
        ReadFolder(list, _userFolder, $@"HKCU\{Approved}\StartupFolder", "Carpeta Inicio");
        ReadFolder(list, _commonFolder, $@"HKLM\{Approved}\StartupFolder", "Carpeta Inicio (todos)");
        ReadStoreApps(list);
        return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public void SetEnabled(StartupEntry e, bool enabled)
    {
        // What there was before LagOS, unless that was "off" too
        if (enabled && _registry.Restore(e.StateKey, e.StateName) &&
            (e.IsStoreApp ? _registry.Get(e.StateKey, e.StateName) is 2 or 4 : IsApproved(e.StateKey, e.StateName))) return;

        if (e.IsStoreApp)
        {
            _registry.Set(e.StateKey, "State", enabled ? StoreEnabled : StoreDisabledByUser);
            return;
        }
        // 12 bytes: 2 = on, 3 = off, followed by the time it was turned off
        var data = new byte[12];
        data[0] = (byte)(enabled ? 2 : 3);
        if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        _registry.Set(e.StateKey, e.StateName, data);
    }

    // No switch written yet means it runs; an odd first byte means it is off.
    private bool IsApproved(string key, string name) =>
        _registry.Get(key, name) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0;

    private void ReadRun(List<StartupEntry> into, string runKey, string stateKey, string source)
    {
        using var run = _registry.Open(runKey);
        if (run == null) return;
        foreach (var name in run.GetValueNames())
        {
            if (name.Length == 0 || run.GetValue(name)?.ToString() is not { Length: > 0 } command) continue;
            into.Add(new StartupEntry(name, command, source, stateKey, name, false, IsApproved(stateKey, name)));
        }
    }

    private void ReadFolder(List<StartupEntry> into, string folder, string stateKey, string source)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var file = Path.GetFileName(path);
            if (file.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            into.Add(new StartupEntry(Path.GetFileNameWithoutExtension(file), path, source, stateKey, file, false, IsApproved(stateKey, file)));
        }
    }

    private void ReadStoreApps(List<StartupEntry> into)
    {
        using var root = _registry.Open(StoreApps);
        if (root == null) return;
        foreach (var package in root.GetSubKeyNames())
        {
            using var pkg = root.OpenSubKey(package);
            foreach (var task in pkg?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var k = pkg!.OpenSubKey(task);
                if (k?.GetValue("State") is not int state) continue;
                // "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" -> "WhatsAppDesktop"
                var name = package.Split('_')[0].Split('.').Last();
                into.Add(new StartupEntry(name, package, "App de la Tienda", $@"{StoreApps}\{package}\{task}", "State", true, state is 2 or 4));
            }
        }
    }
}
