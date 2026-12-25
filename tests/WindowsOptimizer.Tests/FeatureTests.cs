namespace WindowsOptimizer.Tests;

using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using Xunit;

public class FeatureTests
{
    [Theory]
    [InlineData("v1.5.0", "1.4.0", "1.5.0")]
    [InlineData("v1.4.0", "1.4.0", null)]
    [InlineData("v1.10.0", "1.9.0", "1.10.0")]
    [InlineData("v1.3.0", "1.4.0", null)]
    [InlineData("beta", "1.4.0", null)]
    public void Only_a_higher_release_is_an_update(string tag, string current, string? expected) =>
        Assert.Equal(expected, UpdateCheck.Newer($"{{\"tag_name\":\"{tag}\"}}", current));

    [Fact]
    public void Reads_the_winget_table_by_column_position()
    {
        static string Row(string name, string id, string current, string available) => $"{name,-20}{id,-24}{current,-12}{available,-12}winget";
        var table = "\r   - \r" + Row("Nombre", "Id", "Versión", "Disponible") + "\n" + new string('-', 74) + "\n" +
            Row("7-Zip (x64)", "7zip.7zip", "26.05", "26.06") + "\n" +
            Row("Python Launcher", "Python.Launcher", "< 3.15.2", "3.15.3") + "\n" +
            Row("Cut off", "Some.Very.Long.Id…", "1", "2") + "\n" +
            Row("Bad", "x&calc", "1", "2") + "\n" +
            "2 actualizaciones disponibles.\n";

        Assert.Equal(new[] { new PackageUpdate("7-Zip (x64)", "7zip.7zip", "26.05", "26.06"), new PackageUpdate("Python Launcher", "Python.Launcher", "< 3.15.2", "3.15.3") },
            Winget.Parse(table));
        Assert.Empty(Winget.Parse("No se encontró ningún paquete instalado."));
    }

    [Fact]
    public void Folder_sizes_add_up_and_the_biggest_comes_first()
    {
        var root = Directory.CreateTempSubdirectory("lagos-disk").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "big", "inner"));
            File.WriteAllBytes(Path.Combine(root, "big", "inner", "a"), new byte[300]);
            File.WriteAllBytes(Path.Combine(root, "medium"), new byte[200]);
            File.WriteAllBytes(Path.Combine(root, "tiny"), new byte[5]);

            var scan = DiskUsage.Scan(root, smallest: 100);

            Assert.Equal(505, scan.Size);
            Assert.Equal(new[] { "big", "medium" }, scan.Children.Select(c => c.Name));
            Assert.Equal(300, scan.Children[0].Children.Single().Size);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Cleaning_a_category_only_deletes_what_it_names()
    {
        var root = Directory.CreateTempSubdirectory("lagos-clean").FullName;
        try
        {
            foreach (var profile in new[] { "one", "two" })
            {
                Directory.CreateDirectory(Path.Combine(root, profile, "Cache"));
                File.WriteAllBytes(Path.Combine(root, profile, "Cache", "data"), new byte[10]);
                File.WriteAllText(Path.Combine(root, profile, "Passwords"), "keep");
            }
            File.WriteAllBytes(Path.Combine(root, "thumbcache_1.db"), new byte[7]);
            File.WriteAllText(Path.Combine(root, "other.db"), "keep");
            var browser = new CleanCategory("b", "", new[] { Path.Combine(root, "*", "Cache") });
            var thumbs = new CleanCategory("t", "", new[] { root }, "thumbcache_*.db");

            Assert.Equal(20, CacheCleaner.Size(browser));
            Assert.Equal(7, CacheCleaner.Size(thumbs));
            Assert.Equal(27, await CacheCleaner.CleanAsync(new[] { browser, thumbs }));
            Assert.Equal(new[] { "Passwords", "Passwords", "other.db" }, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Browser_and_update_caches_are_never_cleaned_without_being_ticked() =>
        Assert.Equal(new[] { "Caché de navegadores", "Descargas de Windows Update" }, CacheCleaner.Categories.Where(c => !c.Default).Select(c => c.Name));

    [Fact]
    public void A_disk_that_reports_nothing_says_so()
    {
        var disks = DiskHealth.Parse("Good|SSD|Healthy|500|35|3|1200\r\nQuiet|Unspecified|Warning|100|0|0|\r\nnoise\r\n");

        Assert.Equal((35, 3, 1200L), (disks[0].Temperature, disks[0].Wear, disks[0].Hours));
        Assert.Equal(("Disco", null, null, null), (disks[1].Kind, disks[1].Temperature, disks[1].Wear, disks[1].Hours));
        Assert.False(disks[1].IsHealthy);
    }

    [Fact]
    public void Only_older_copies_of_the_same_driver_are_removed()
    {
        var all = Drivers.Parse("oem1.inf|nv.inf|NVIDIA|Display|31.0.1|2025-01-01\n" +
                                "oem2.inf|nv.inf|NVIDIA|Display|31.0.10|2026-01-01\n" +
                                "oem3.inf|nv.inf|Other|Display|1.0|2020-01-01\n" +
                                "oem4.inf|audio.inf|Realtek|MEDIA|6.0|2024-01-01\n" +
                                "disk.inf|disk.inf|Microsoft|DiskDrive|10.0|2019-01-01\n");

        Assert.Equal(4, all.Count); // Windows' own drivers are not oemNN.inf
        Assert.Equal("oem1.inf", Drivers.Old(all).Single().Published);
    }

    [Fact]
    public async Task Game_mode_applies_while_a_game_runs_and_puts_everything_back()
    {
        using var box = new Sandbox();
        var tweak = SystemTweaks.Get("gamedvr") with { Apply = Array.Empty<string>(), Undo = Array.Empty<string>(), Check = null };
        var profile = new OptimizationProfile("Test", "", new[] { "Fax", "Spooler" }, new[] { tweak });
        var running = new List<string>();
        var calls = new List<string>();
        var services = Fake<IServiceManager>.Create((name, a) =>
        {
            if (name == "GetAllServicesAsync")
                return Task.FromResult<IReadOnlyList<ServiceInfo>>(new[] { Service("Fax", ServiceStatus.Running), Service("Spooler", ServiceStatus.Stopped), Service("Other", ServiceStatus.Running) });
            calls.Add($"{name} {a[0]}");
            return Task.FromResult(new ServiceOperationResult(true, (string)a[0]!, "", null));
        });
        var file = Path.Combine(box.Folder, "game.json");
        GameMode Open() => new(box.Engine(19045), services, Fake<IAdminRightsChecker>.Create((n, _) => n == "IsRunningAsAdmin" ? true : null),
            NullLogger<GameMode>.Instance, file, () => running, profile);
        var sent = WindowsOptimizer.App.Services.Toast.Sender;
        WindowsOptimizer.App.Services.Toast.Sender = (_, _) => { };
        try
        {
            var mode = Open();
            mode.AddGame(@"C:\Games\Doom.exe");
            mode.SetEnabled(true);
            var (key, value) = (tweak.Registry[0].Key, tweak.Registry[0].Name);

            await mode.TickAsync();
            Assert.False(mode.Active);

            running.Add("doom");
            await mode.TickAsync();
            Assert.True(mode.Active);
            Assert.Equal(tweak.Registry[0].On, box.Registry.Get(key, value));
            Assert.Equal(new[] { "StopServiceAsync Fax" }, calls); // only what was running and is in the profile

            running.Clear();
            var reopened = Open(); // LagOS was closed in the middle of the game
            await reopened.TickAsync();
            Assert.False(reopened.Active);
            Assert.Null(box.Registry.Get(key, value));
            Assert.Equal("StartServiceAsync Fax", calls.Last());
        }
        finally { WindowsOptimizer.App.Services.Toast.Sender = sent; }
    }

    private static ServiceInfo Service(string name, ServiceStatus status) =>
        new(name, name, "", status, ServiceStartupType.Manual, ServiceOptimizationCategory.SafeToDisable, default, "", false, true);
}
