namespace WindowsOptimizer.App.Services;

using System.IO;

/// <summary>Deletes regenerable caches (temp files, thumbnails, shader and crash caches). Locked files are skipped.</summary>
public static class CacheCleaner
{
    /// <summary>Returns the bytes actually freed.</summary>
    public static Task<long> CleanAsync() => Task.Run(() =>
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        var folders = new[]
        {
            Path.GetTempPath(), Path.Combine(win, "Temp"),
            Path.Combine(local, @"Microsoft\Windows\INetCache"), Path.Combine(local, "D3DSCache"),
            Path.Combine(local, "CrashDumps"), Path.Combine(local, @"Microsoft\Windows\WER"),
            Path.Combine(common, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(common, @"Microsoft\Windows\WER\ReportQueue"),
        };

        long freed = 0;
        foreach (var f in folders) freed += DeleteContents(f);

        // Explorer thumbnail caches live next to other files that must stay.
        var explorer = Path.Combine(local, @"Microsoft\Windows\Explorer");
        if (Directory.Exists(explorer))
            foreach (var file in Directory.EnumerateFiles(explorer, "thumbcache_*.db")) freed += TryDelete(file);
        return freed;
    });

    public static long DeleteContents(string dir)
    {
        long freed = 0;
        if (!Directory.Exists(dir)) return 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir)) freed += TryDelete(file);
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                // A junction or link leads outside the cache: neither follow nor remove it
                if (new DirectoryInfo(sub).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue; // a vanished folder reads -1: skipped too
                freed += DeleteContents(sub);
                try { Directory.Delete(sub); } catch { /* not empty or in use */ }
            }
        }
        catch { /* access denied: skip this folder */ }
        return freed;
    }

    private static long TryDelete(string file)
    {
        try
        {
            var size = new FileInfo(file).Length;
            File.Delete(file);
            return size;
        }
        catch { return 0; } // locked by a running program
    }
}
