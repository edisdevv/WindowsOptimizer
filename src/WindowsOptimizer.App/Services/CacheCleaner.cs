namespace WindowsOptimizer.App.Services;

using System.IO;

/// <summary>Files under Pattern only, or everything inside the folders. Default ones are what "Borrar caché" deletes.</summary>
public sealed record CleanCategory(string Name, string Description, string[] Paths, string? Pattern = null, bool Default = true);

/// <summary>Deletes regenerable caches (temp files, thumbnails, shader and crash caches). Locked files are skipped.</summary>
public static class CacheCleaner
{
    /// <summary>Folders whose contents can be deleted. A "*" folder stands for every browser profile.</summary>
    public static IReadOnlyList<CleanCategory> Categories { get; } = BuildCategories();

    private static IReadOnlyList<CleanCategory> BuildCategories()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string Local(string path) => Path.Combine(local, path);
        var browsers = new[] { @"Google\Chrome", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser" }
            .SelectMany(b => new[] { @"Cache\Cache_Data", "Code Cache", "GPUCache" }.Select(c => Local($@"{b}\User Data\*\{c}")))
            .Append(Local(@"Mozilla\Firefox\Profiles\*\cache2")).ToArray();

        return new[]
        {
            new CleanCategory("Archivos temporales", "Restos de instaladores y programas.", new[] { Path.GetTempPath(), Path.Combine(win, "Temp") }),
            new CleanCategory("Miniaturas", "Windows las vuelve a crear al abrir cada carpeta.", new[] { Local(@"Microsoft\Windows\Explorer") }, "thumbcache_*.db"),
            new CleanCategory("Caché gráfica", "Sombreadores guardados por los juegos; se rehacen solos.", new[] { Local("D3DSCache") }),
            new CleanCategory("Caché de Internet de Windows", "La usan Windows y algunos programas.", new[] { Local(@"Microsoft\Windows\INetCache") }),
            new CleanCategory("Informes de error y volcados", "Solo sirven para investigar fallos.", new[]
            {
                Local("CrashDumps"), Local(@"Microsoft\Windows\WER"),
                Path.Combine(common, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(common, @"Microsoft\Windows\WER\ReportQueue"),
            }),
            new CleanCategory("Caché de navegadores", "Chrome, Edge, Brave y Firefox. Ciérralos antes; no borra contraseñas ni historial.", browsers, Default: false),
            new CleanCategory("Descargas de Windows Update", "Instaladores de actualizaciones ya descargados.", new[] { Path.Combine(win, @"SoftwareDistribution\Download") }, Default: false),
        };
    }

    /// <summary>Returns the bytes actually freed.</summary>
    public static Task<long> CleanAsync() => CleanAsync(Categories.Where(c => c.Default));

    public static Task<long> CleanAsync(IEnumerable<CleanCategory> categories)
    {
        var list = categories.ToList();
        return Task.Run(() =>
        {
            long freed = 0;
            foreach (var category in list)
                foreach (var folder in Folders(category))
                    if (category.Pattern == null) freed += DeleteContents(folder);
                    else foreach (var file in Directory.EnumerateFiles(folder, category.Pattern)) freed += TryDelete(file);
            return freed;
        });
    }

    /// <summary>What cleaning the category would free. Locked files are counted too.</summary>
    public static long Size(CleanCategory category) => Folders(category).Sum(f => category.Pattern == null
        ? DiskUsage.Scan(f, long.MaxValue).Size
        : new DirectoryInfo(f).EnumerateFiles(category.Pattern).Sum(x => x.Length));

    private static IEnumerable<string> Folders(CleanCategory category) => category.Paths.SelectMany(path =>
    {
        var star = path.IndexOf('*');
        if (star < 0) return new[] { path };
        var root = path[..(star - 1)];
        return Directory.Exists(root) ? Directory.GetDirectories(root).Select(d => d + path[(star + 1)..]).ToArray() : Array.Empty<string>();
    }).Where(Directory.Exists);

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
