namespace WindowsOptimizer.App.Services;

using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public sealed record InstalledApp(
    string RegistryHive,      // "HKLM64", "HKLM32" or "HKCU"
    string KeyName,
    string Name,
    string Publisher,
    string Version,
    string? InstallLocation,
    string UninstallString,
    long EstimatedSizeBytes,
    string? DisplayIcon = null);

/// <summary>What the uninstall will remove besides the app itself; shown to the user before anything runs.</summary>
public sealed record CleanupPlan(
    IReadOnlyList<(string Path, long Bytes)> Folders,
    IReadOnlyList<string> Files,
    IReadOnlyList<(RegistryHive Hive, RegistryView View, string SubKey)> RegistryKeys)
{
    public long TotalBytes => Folders.Sum(f => f.Bytes);
    public bool IsEmpty => Folders.Count == 0 && Files.Count == 0 && RegistryKeys.Count == 0;
}

public sealed record UninstallResult(bool Completed, string Message, long FreedBytes, bool IsEstimate, IReadOnlyList<string> Failed);

public sealed class AppUninstaller
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    // Folders/keys that are shared with Windows or other software: never touched, even if the name matches.
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Windows", "Windows NT", "Common Files", "Microsoft Shared", "Programs", "Packages",
        "Temp", "WindowsApps", "Classes", "Policies", "Internet Explorer", "Windows Defender", "Microsoft.NET", ".minecraft"
    };

    public IReadOnlyList<InstalledApp> GetInstalledApps()
    {
        var apps = new List<InstalledApp>();
        Read(apps, RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64");
        Read(apps, RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32");
        Read(apps, RegistryHive.CurrentUser, RegistryView.Default, "HKCU");

        // Same app can be registered in both HKLM views
        return apps
            .GroupBy(a => (a.Name.ToLowerInvariant(), a.Version))
            .Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static void Read(List<InstalledApp> into, RegistryHive hive, RegistryView view, string tag)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var root = baseKey.OpenSubKey(UninstallPath);
            if (root == null) return;

            foreach (var keyName in root.GetSubKeyNames())
            {
                using var k = root.OpenSubKey(keyName);
                if (k == null) continue;

                var name = k.GetValue("DisplayName") as string;
                var uninstall = k.GetValue("UninstallString") as string;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(uninstall)) continue;
                if (Convert.ToInt32(k.GetValue("SystemComponent") ?? 0) == 1) continue;                  // hidden system parts
                if (k.GetValue("ParentKeyName") != null || k.GetValue("ParentDisplayName") != null) continue; // updates/patches
                if (name.StartsWith("Update for", StringComparison.OrdinalIgnoreCase)) continue;

                var sizeKb = Convert.ToInt64(k.GetValue("EstimatedSize") ?? 0);
                var location = (k.GetValue("InstallLocation") as string)?.Trim().Trim('"');

                into.Add(new InstalledApp(tag, keyName, name.Trim(),
                    (k.GetValue("Publisher") as string)?.Trim() ?? "",
                    (k.GetValue("DisplayVersion") as string)?.Trim() ?? "",
                    string.IsNullOrWhiteSpace(location) ? null : location,
                    uninstall.Trim(), sizeKb * 1024, k.GetValue("DisplayIcon") as string));
            }
        }
        catch (Exception) { /* a locked hive just yields fewer apps */ }
    }

    /// <summary>The app's own logo, or null when nothing on disk has it.</summary>
    public static ImageSource? LoadIcon(InstalledApp app) =>
        ExtractIcon(ParseIconLocation(app.DisplayIcon)) ?? InstallerIcon(app) ?? FolderIcon(app) ?? UninstallerIcon(app);

    /// <summary>MSI programs often leave DisplayIcon empty and keep the icon in Windows Installer's own key.</summary>
    private static ImageSource? InstallerIcon(InstalledApp app)
    {
        if (PackedGuid(app.KeyName) is not { } packed) return null;
        using var key = Registry.ClassesRoot.OpenSubKey($@"Installer\Products\{packed}");
        return ExtractIcon(ParseIconLocation(key?.GetValue("ProductIcon") as string));
    }

    /// <summary>The program's .exe in its install folder; only one named like the program, so no wrong logo shows.</summary>
    private static ImageSource? FolderIcon(InstalledApp app)
    {
        if (Normalize(app.InstallLocation) is not { } folder || folder.StartsWith(@"\\") || !Directory.Exists(folder)) return null;

        static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        var name = Letters(app.Name);
        try
        {
            var exe = Directory.EnumerateFiles(folder, "*.exe")
                .FirstOrDefault(f => Letters(Path.GetFileNameWithoutExtension(f)) is { Length: >= 3 } stem && name.StartsWith(stem));
            return ExtractIcon((exe ?? Path.Combine(folder, "app.ico"), 0));
        }
        catch (Exception) { return null; } // folder we may not read
    }

    private static ImageSource? UninstallerIcon(InstalledApp app)
    {
        var exe = SplitCommand(app.UninstallString).Exe;
        // Those hosts would show their own icon, not the app's
        return Path.GetFileNameWithoutExtension(exe).ToLowerInvariant() is "msiexec" or "cmd" or "rundll32"
            ? null : ExtractIcon((exe, 0));
    }

    /// <summary>A product code the way Windows Installer names its registry keys, or null if it is not one.</summary>
    public static string? PackedGuid(string keyName)
    {
        if (!keyName.StartsWith('{') || !Guid.TryParse(keyName, out var guid)) return null;
        var n = guid.ToString("N").ToUpperInvariant();
        var head = string.Concat(n[..8].Reverse()) + string.Concat(n[8..12].Reverse()) + string.Concat(n[12..16].Reverse());
        return head + string.Concat(n[16..].Chunk(2).Select(pair => $"{pair[1]}{pair[0]}"));
    }

    /// <summary>Splits '"C:\x\app.exe",2' into path and icon index.</summary>
    public static (string Path, int Index) ParseIconLocation(string? value)
    {
        value = value?.Trim() ?? "";
        var index = 0;
        var comma = value.LastIndexOf(',');
        if (comma >= 0 && int.TryParse(value[(comma + 1)..], out var parsed)) (value, index) = (value[..comma], parsed);
        return (value.Trim().Trim('"'), index);
    }

    private static ImageSource? ExtractIcon((string Path, int Index) location)
    {
        var (path, index) = location;
        // No network paths: reading an icon must not make the elevated app authenticate to a server
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || !File.Exists(path)) return null;

        var large = new IntPtr[1];
        if (ExtractIconEx(path, index, large, null, 1) == 0 || large[0] == IntPtr.Zero) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze(); // built off the UI thread
            return image;
        }
        catch (Exception) { return null; }
        finally { DestroyIcon(large[0]); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[]? small, uint count);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    /// <summary>Works out which leftovers belong to the app, measuring their size BEFORE uninstalling.</summary>
    public CleanupPlan BuildPlan(InstalledApp app, IEnumerable<InstalledApp>? allApps = null)
    {
        var folders = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        var keys = new List<(RegistryHive, RegistryView, string)>();

        var others = (allApps ?? Array.Empty<InstalledApp>())
            .Where(o => o.KeyName != app.KeyName || o.RegistryHive != app.RegistryHive)
            // Both folders: a game can be installed elsewhere and still keep its uninstaller in a shared one
            .SelectMany(o => new[] { Normalize(o.InstallLocation), Normalize(Path.GetDirectoryName(SplitCommand(o.UninstallString).Exe)) })
            .OfType<string>().ToList();
        bool Shared(string path) => Normalize(path) is { } p && others.Any(o => o.StartsWith(p, StringComparison.OrdinalIgnoreCase));

        // With "://" in the arguments the exe is a launcher (Steam, Epic), not the app's own uninstaller
        var location = app.InstallLocation == null && SplitCommand(app.UninstallString).Args.Contains("://") ? null : FolderOf(app);
        if (location != null && Shared(location)) location = null;
        location = location?.TrimEnd('\\');

        var names = new List<string> { Sanitize(app.Name) };
        // A leaf that is part of the publisher's name ("Intel") belongs to the whole vendor
        var leaf = Path.GetFileName(location) ?? "";
        if (app.Publisher.Contains(leaf, StringComparison.OrdinalIgnoreCase)) leaf = "";
        // "7-Zip 26.05 (x64 edition)" -> "7-Zip": folders rarely carry version/arch. Skipped when another
        // installed app shares the short name (e.g. several versions of one product) so a sibling's folder is safe.
        var shortName = ShortName(app.Name);
        if (shortName.Length >= 3 && !shortName.Equals(app.Name, StringComparison.OrdinalIgnoreCase)
            && !(allApps ?? Array.Empty<InstalledApp>()).Any(o => o.KeyName != app.KeyName && ShortName(o.Name).Equals(shortName, StringComparison.OrdinalIgnoreCase)))
            names.Add(shortName);

        bool Usable(string n) => n.Length >= 3 && !Protected.Contains(n);
        names = names.Where(Usable).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // The leaf of the install folder is only searched in the data folders, never among the programs
        var dataNames = Usable(leaf) ? names.Append(leaf).Distinct(StringComparer.OrdinalIgnoreCase).ToList() : names;
        var dataRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
        };

        var publisher = Sanitize(app.Publisher);
        var useVendor = publisher.Length >= 3 && !Protected.Contains(publisher);

        var roots = GetRoots();

        void AddFolder(string path)
        {
            if (!IsSafeFolder(path, roots) || folders.ContainsKey(path) || !Directory.Exists(path) || Shared(path)) return;
            folders[path] = DirSize(path);
        }

        if (location != null) AddFolder(location);
        foreach (var root in roots)
            foreach (var n in dataRoots.Contains(root) ? dataNames : names)
            {
                AddFolder(Path.Combine(root, n));
                if (useVendor) AddFolder(Path.Combine(root, publisher, n));
            }

        // Shortcuts
        var shortcutDirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
        };
        foreach (var dir in shortcutDirs.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)))
        {
            var lnk = Path.Combine(dir, Sanitize(app.Name) + ".lnk");
            if (File.Exists(lnk)) files.Add(lnk);
            var folder = Path.Combine(dir, Sanitize(app.Name));
            if (dir.Contains("Programs", StringComparison.OrdinalIgnoreCase) && Directory.Exists(folder) && Usable(Sanitize(app.Name)) && !Shared(folder))
                folders[folder] = DirSize(folder);
        }

        // Registry settings the app keeps under its own name
        foreach (var n in dataNames)
        {
            var subs = new List<string> { $@"SOFTWARE\{n}" };
            if (useVendor) subs.Add($@"SOFTWARE\{publisher}\{n}");
            foreach (var sub in subs)
            {
                if (KeyExists(RegistryHive.CurrentUser, RegistryView.Default, sub)) keys.Add((RegistryHive.CurrentUser, RegistryView.Default, sub));
                if (KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, sub)) keys.Add((RegistryHive.LocalMachine, RegistryView.Registry64, sub));
                if (KeyExists(RegistryHive.LocalMachine, RegistryView.Registry32, sub)) keys.Add((RegistryHive.LocalMachine, RegistryView.Registry32, sub));
            }
        }

        return new CleanupPlan(folders.Select(f => (f.Key, f.Value)).ToList(), files, keys.Distinct().ToList());
    }

    /// <summary>Runs the app's own uninstaller; only if the app really got unregistered is the leftover cleanup applied.</summary>
    public async Task<UninstallResult> UninstallAsync(InstalledApp app, CleanupPlan plan, CancellationToken ct = default)
    {
        var (exe, args) = SplitCommand(app.UninstallString);
        // MSI apps register "/I{GUID}" (modify/repair dialog); "/X{GUID}" is the actual uninstall
        if (Path.GetFileName(exe).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase))
            args = System.Text.RegularExpressions.Regex.Replace(args, @"/I(?=\s*\{)", "/X", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
            if (proc != null) await proc.WaitForExitAsync(ct);
        }
        catch (Exception ex)
        {
            // Includes the user declining the UAC prompt
            return new UninstallResult(false, $"No se pudo iniciar el desinstalador: {ex.Message}", 0, false, Array.Empty<string>());
        }

        // Some uninstallers hand off to another process and exit; wait for the registry entry to go away.
        var gone = false;
        for (var i = 0; i < 90 && !gone; i++)
        {
            gone = !StillRegistered(app);
            if (!gone) await Task.Delay(1000, ct);
        }
        if (!gone)
            return new UninstallResult(false,
                "La aplicación sigue instalada (¿cancelaste el desinstalador?). No se borró nada más.", 0, false, Array.Empty<string>());

        var failed = new List<string>();
        long freed = 0;

        await Task.Run(() =>
        {
            foreach (var (path, bytes) in plan.Folders)
            {
                try { if (Directory.Exists(path)) Directory.Delete(path, true); freed += bytes; }
                catch (Exception) { failed.Add(path); freed += bytes - Math.Min(bytes, DirSizeSafe(path)); }
            }
            foreach (var f in plan.Files)
            {
                try { File.Delete(f); } catch (Exception) { failed.Add(f); }
            }
            foreach (var (hive, view, sub) in plan.RegistryKeys)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    baseKey.DeleteSubKeyTree(sub, false);
                }
                catch (Exception) { failed.Add($"{hive}\\{sub}"); }
            }

            // Remove vendor folders left empty by the cleanup
            var roots = GetRoots();
            foreach (var parent in plan.Folders.Select(f => Path.GetDirectoryName(f.Path)).Where(p => p != null).Distinct())
            {
                try
                {
                    if (parent != null && IsSafeFolder(parent, roots) && Directory.Exists(parent)
                        && !Directory.EnumerateFileSystemEntries(parent).Any())
                        Directory.Delete(parent);
                }
                catch (Exception) { }
            }
        }, ct);

        var estimate = false;
        if (freed == 0 && app.EstimatedSizeBytes > 0) { freed = app.EstimatedSizeBytes; estimate = true; }

        return new UninstallResult(true, "Aplicación desinstalada", freed, estimate, failed);
    }

    private bool StillRegistered(InstalledApp app)
    {
        var (hive, view) = app.RegistryHive switch
        {
            "HKCU" => (RegistryHive.CurrentUser, RegistryView.Default),
            "HKLM32" => (RegistryHive.LocalMachine, RegistryView.Registry32),
            _ => (RegistryHive.LocalMachine, RegistryView.Registry64)
        };
        return KeyExists(hive, view, $@"{UninstallPath}\{app.KeyName}");
    }

    private static bool KeyExists(RegistryHive hive, RegistryView view, string sub)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var k = baseKey.OpenSubKey(sub);
            return k != null;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Splits '"C:\x\u.exe" /S' or 'MsiExec.exe /X{...}' into program and arguments.</summary>
    private static (string Exe, string Args) SplitCommand(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            if (end > 0) return (command[1..end], command[(end + 1)..].Trim());
        }
        var idx = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (idx > 0) return (command[..(idx + 4)], command[(idx + 4)..].Trim());
        return ("cmd.exe", $"/c start \"\" {command}"); // protocol handlers such as steam://uninstall/...
    }

    private static string? FolderOf(InstalledApp app) =>
        Normalize(app.InstallLocation ?? Path.GetDirectoryName(SplitCommand(app.UninstallString).Exe));

    /// <summary>Full path ending in '\', or null when the registry value is not a usable absolute path.</summary>
    private static string? Normalize(string? path)
    {
        try
        {
            path = path?.Trim().Trim('"');
            return string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ? null : Path.GetFullPath(path).TrimEnd('\\') + "\\";
        }
        catch (Exception) { return null; }
    }

    private static List<string> GetRoots() => new[]
    {
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
    }.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static string ShortName(string name)
    {
        var n = System.Text.RegularExpressions.Regex.Replace(name, @"\(.*?\)", " ");
        n = System.Text.RegularExpressions.Regex.Replace(n, @"\s+(v|version\s*)?\d[\w.\-]*.*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return Sanitize(n);
    }

    // Windows ignores trailing dots and spaces, so "..." would name the parent folder
    private static string Sanitize(string s) => string.Concat(s.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim().TrimEnd('.', ' ');

    /// <summary>Must sit strictly inside one of the known app-data roots and not be a shared/system folder.</summary>
    private static bool IsSafeFolder(string path, IEnumerable<string> roots)
    {
        try
        {
            var full = Path.GetFullPath(path).TrimEnd('\\');
            foreach (var root in roots)
            {
                var r = Path.GetFullPath(root).TrimEnd('\\') + "\\";
                if (full.StartsWith(r, StringComparison.OrdinalIgnoreCase) && full.Length > r.Length)
                {
                    var first = full[r.Length..].Split('\\')[0];
                    var leaf = Path.GetFileName(full);
                    return !Protected.Contains(first) && !Protected.Contains(leaf) && leaf.Length >= 3;
                }
            }
        }
        catch (Exception) { }
        return false;
    }

    private static long DirSize(string path)
    {
        long total = 0;
        try
        {
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                total += f.Length;
        }
        catch (Exception) { }
        return total;
    }

    private static long DirSizeSafe(string path) => Directory.Exists(path) ? DirSize(path) : 0;
}
