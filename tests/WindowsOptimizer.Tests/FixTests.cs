namespace WindowsOptimizer.Tests;

using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using WindowsOptimizer.Core.Infrastructure;
using System.Windows.Automation;
using System.Windows.Controls;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;
using Xunit;

public class FixTests
{
    [Theory]
    [InlineData(@"""C:\x\app.exe"",0", @"C:\x\app.exe", 0)]
    [InlineData(@"C:\x\a,b\app.exe,-101", @"C:\x\a,b\app.exe", -101)]
    [InlineData(@"C:\x\a,b\app.ico", @"C:\x\a,b\app.ico", 0)]
    [InlineData(null, "", 0)]
    public void Icon_locations_split_into_path_and_index(string? value, string path, int index) =>
        Assert.Equal((path, index), AppUninstaller.ParseIconLocation(value));

    [Fact]
    public void Product_codes_are_packed_the_way_Windows_Installer_names_them()
    {
        Assert.Equal("96F071321C0420726250000010000000", AppUninstaller.PackedGuid("{23170F69-40C1-2702-2605-000001000000}"));
        Assert.Null(AppUninstaller.PackedGuid("Discord"));
    }

    [Fact]
    public void Uninstalling_never_plans_a_folder_that_other_programs_use()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), $"LagOSTests-{Guid.NewGuid():N}");
        try
        {
            string Dir(params string[] parts) => Directory.CreateDirectory(Path.Combine(parts.Prepend(root).ToArray())).FullName;
            InstalledApp App(string name, string? location, string uninstall = "MsiExec.exe /X{1}", string publisher = "") =>
                new("HKCU", name, $"LagOSTest {name}", publisher, "1", location, uninstall, 0);
            var steam = Dir("Steam");
            var office = Dir("Office");
            var outer = Dir("Outer");
            var inner = Dir("Outer", "Inner");
            var vendor = Dir("Intel");

            var launcher = App("Steam", null, $"\"{steam}\\uninstall.exe\"");
            var game = App("Game", null, $"\"{steam}\\steam.exe\" steam://uninstall/1");
            var word = App("Word", office);
            var excel = App("Excel", $"\"{office.Replace('\\', '/')}/\"");
            var big = App("Big", outer);
            var small = App("Small", inner);
            var lone = App("Lone", Dir("Lone"));
            var chip = App("Chip", vendor, publisher: "Intel Corporation");
            var broken = App("Broken", "C:\\a\0b");
            var agent = Dir("Agent");
            var client = App("Client", agent);
            var elsewhere = App("Elsewhere", @"Z:\Games\Elsewhere", $"\"{agent}\\uninstall.exe\"");
            var all = new[] { launcher, game, word, excel, big, small, lone, chip, broken, client, elsewhere };
            var dots = App("Dots", null) with { Name = "..." };
            string[] Plan(InstalledApp a) => new AppUninstaller().BuildPlan(a, all).Folders.Select(f => f.Path).ToArray();

            Assert.Empty(Plan(game));
            Assert.Empty(Plan(dots)); // never the whole Programs folder
            Assert.Empty(Plan(word));
            Assert.Empty(Plan(big));
            Assert.Empty(Plan(client)); // another app's uninstaller lives there
            Assert.Equal(new[] { inner }, Plan(small));
            Assert.Equal(new[] { lone.InstallLocation! }, Plan(lone));
            Assert.Equal(new[] { vendor }, Plan(chip)); // its own folder, never "Intel" as a name elsewhere
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void Cache_cleaning_does_not_follow_junctions()
    {
        var root = Directory.CreateTempSubdirectory("lagos-tests").FullName;
        var link = Path.Combine(root, "cache", "link");
        try
        {
            var kept = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "mine")).FullName, "kept.txt");
            var sub = Directory.CreateDirectory(Path.Combine(root, "cache", "sub")).FullName;
            File.WriteAllText(kept, "x");
            File.WriteAllText(Path.Combine(sub, "old.tmp"), "xx");
            using (var mk = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{Path.GetDirectoryName(kept)}\"") { CreateNoWindow = true })!) mk.WaitForExit();
            Assert.True(Directory.Exists(link));

            Assert.Equal(2, CacheCleaner.DeleteContents(Path.Combine(root, "cache")));
            Assert.True(File.Exists(kept));
            Assert.True(Directory.Exists(link)); // skipped, not removed
            Assert.False(Directory.Exists(sub));
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link); // the link itself, not what is behind it
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task A_tweak_that_fails_to_turn_on_leaves_the_registry_as_it_was()
    {
        using var box = new Sandbox();
        box.Registry.Set(@"HKCU\Software\X", "A", 7);
        var tweak = new SystemTweak("x", "g", "t", "d")
        {
            Registry = new[] { new RegValue(@"HKCU\Software\X", "A", 1), new RegValue(@"HKCU\Software\X", "B", 1) },
            Apply = new[] { "throw 'falla'" },
        };

        var (ok, message) = await box.Engine().SetAsync(tweak, true);

        Assert.False(ok);
        Assert.Contains("falla", message);
        Assert.Equal(7, box.Registry.Get(@"HKCU\Software\X", "A"));
        Assert.Null(box.Registry.Get(@"HKCU\Software\X", "B"));
        Assert.Equal("{}", File.ReadAllText(Path.Combine(box.Folder, "originals.json")));
    }

    [Fact]
    public async Task A_damaged_originals_file_is_moved_aside()
    {
        using var box = new Sandbox();
        var file = Path.Combine(box.Folder, "originals.json");
        File.WriteAllText(file, "{ roto");
        var tweak = new SystemTweak("x", "g", "t", "d") { Registry = new[] { new RegValue(@"HKCU\Software\X", "A", 1) } };

        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, true));
        Assert.Equal("{ roto", File.ReadAllText(file + ".bad"));
    }

    [Theory]
    [InlineData("Core", WindowsEdition.Home), InlineData("ProfessionalN", WindowsEdition.Pro), InlineData("EnterpriseS", WindowsEdition.Enterprise)]
    [InlineData("ProfessionalEducationN", WindowsEdition.ProEducation), InlineData("ProfessionalWorkstation", WindowsEdition.ProForWorkstations), InlineData("IoTEnterpriseS", WindowsEdition.IoT)]
    public void Editions_are_read_by_prefix(string id, WindowsEdition expected) => Assert.Equal(expected, SystemInfoProvider.ParseEdition(id));

    [Fact]
    public void Icon_buttons_get_a_name_from_their_text_or_tooltip()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var text = new TextBlock { Text = "Salir" };
                var withText = new Button { Content = new StackPanel { Children = { new Border(), text } } };
                var iconOnly = new Button { Content = new Border(), ToolTip = "Borrar" };
                var named = new Button { Content = new Border(), ToolTip = "Borrar" };
                AutomationProperties.SetName(named, "Propio");
                foreach (var b in new[] { withText, iconOnly, named }) Lang.NameButton(b);
                text.Text = "Exit";

                Assert.Equal(new[] { "Exit", "Borrar", "Propio" }, new[] { withText, iconOnly, named }.Select(AutomationProperties.GetName));
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    [Theory]
    [InlineData("DPS", ServiceStartupType.Automatic, true), InlineData("DPS", ServiceStartupType.Disabled, false)]
    [InlineData("RpcSs", ServiceStartupType.Automatic, false), InlineData("RpcSs", ServiceStartupType.Disabled, false)]
    public async Task Only_disabling_a_not_recommended_service_is_refused(string name, ServiceStartupType target, bool accepted)
    {
        var manager = new ServiceManager(NullLogger<ServiceManager>.Instance,
            Fake<IAdminRightsChecker>.Create((method, _) => method == "IsRunningAsAdmin" ? true : null));
        Assert.Equal(accepted, (await manager.ValidateServiceModificationAsync(name, target)).Success); // only reads
    }

    // Built without its constructor, which would create the real backup folder
    private static BackupManager Backups(string folder)
    {
        var manager = (BackupManager)RuntimeHelpers.GetUninitializedObject(typeof(BackupManager));
        typeof(BackupManager).GetField("_backupDirectory", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(manager, folder);
        return manager;
    }

    [Theory, InlineData("RestoreServicesAsync"), InlineData("RestorePrivacyAsync")]
    public async Task A_missing_part_of_a_backup_counts_as_a_failure(string part)
    {
        using var box = new Sandbox();
        var method = typeof(BackupManager).GetMethod(part, BindingFlags.NonPublic | BindingFlags.Instance)!;
        var (restored, failed) = await (Task<(int, int)>)method.Invoke(Backups(box.Folder), new object[] { "gone", CancellationToken.None })!;
        Assert.Equal((0, 1), (restored, failed));
    }

    [Theory, InlineData("{ 'e"), InlineData("no es json"), InlineData("{}")]
    public async Task Importing_a_broken_file_says_it_is_not_a_backup(string content)
    {
        using var box = new Sandbox();
        var file = Path.Combine(box.Folder, "x.wobackup");
        File.WriteAllText(file, content);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => Backups(box.Folder).ImportBackupAsync(file));
        Assert.Equal("El archivo no es una copia de seguridad de LagOS.", error.Message);
    }
}
