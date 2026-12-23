namespace WindowsOptimizer.Tests;

using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using Xunit;

[Collection(nameof(LangTests))] // one test changes a setting that other classes read
public class TweaksPageTests
{
    private static TweaksViewModel Create(Sandbox box, List<string> log, bool accept = true) => new(
        box.Engine(19045),
        Fake<IRestorePointManager>.Create((name, _) =>
        {
            if (name != "CreateRestorePointAsync") return null;
            log.Add("restore point");
            return Task.FromResult(new RestorePointInfo(true, "1", "x", DateTime.UtcNow, default, null));
        }),
        Fake<IChangeLogManager>.Create((_, a) => { if (a.FirstOrDefault() is ChangeLogEntry e) log.Add($"{e.TargetName}: {e.WasSuccessful}"); return null; }),
        Fake<IAdminRightsChecker>.Create((name, _) => name == "IsRunningAsAdmin" ? true : null),
        Fake<IDialogService>.Create((name, a) => { log.Add($"{name}: {a[0]} | {a[1]}"); return name == "ShowConfirmationAsync" ? Task.FromResult(accept) : null; }),
        NullLogger<TweaksViewModel>.Instance);

    [Fact]
    public void Search_ignores_accents_and_word_order_and_respects_the_group()
    {
        using var box = new Sandbox();
        var vm = Create(box, new());
        IEnumerable<string> Found() => vm.Groups.SelectMany(g => g.Rows).Select(r => r.Tweak.Id);

        vm.SearchText = "  HIBERNACION desactivar ";
        Assert.Equal(new[] { "hibernation" }, Found());
        vm.SelectedGroup = SystemTweaks.Dns;
        Assert.True(vm.NothingFound);
        vm.SearchText = "";
        Assert.Equal(8, Found().Count());
        vm.SelectedGroup = TweaksViewModel.AllGroups;
        Assert.Equal(SystemTweaks.All.Count, Found().Count());
    }

    [Fact]
    public async Task Export_then_import_on_another_PC_gives_the_same_registry_tweaks()
    {
        using var first = new Sandbox();
        using var second = new Sandbox();
        var path = Path.Combine(first.Folder, "ajustes.json");
        foreach (var id in new[] { "wpbt", "rdpwarning" }) await first.Engine(19045).SetAsync(SystemTweaks.Get(id), true);
        await Create(first, new()).ExportToAsync(path);
        var (exported, _) = TweakFile.Read(await File.ReadAllTextAsync(path));
        Assert.Contains(SystemTweaks.Get("wpbt"), exported);

        // Only registry tweaks from here on: the export also lists what the real PC has on through PowerShell checks
        await File.WriteAllTextAsync(path, TweakFile.Write(new[] { "wpbt", "rdpwarning", "widgets", "inventado" }));
        var log = new List<string>();
        await Create(second, log, accept: false).ImportFromAsync(path);
        Assert.Contains("⚠ Quitar el aviso de archivos RDP sin firmar", log.Single());
        Assert.Contains("No disponibles en este equipo: 2.", log.Single());
        Assert.Null(second.Registry.Get(SystemTweaks.Get("wpbt").Registry[0].Key, "DisableWpbtExecution")); // cancelled: nothing changed

        log.Clear();
        await Create(second, log).ImportFromAsync(path);
        Assert.Contains("Ajustes activados: 2 de 2.", log.Last());
        Assert.Equal(1, second.Registry.Get(SystemTweaks.Get("wpbt").Registry[0].Key, "DisableWpbtExecution"));
        log.Clear();
        await Create(second, log).ImportFromAsync(path);
        Assert.StartsWith("ShowInfoAsync: Importar ajustes | No hay nada que cambiar.", log.Single());
    }

    [Theory, InlineData(""), InlineData("no es json"), InlineData("[]"), InlineData("{}"), InlineData("{\"app\":\"Otro\",\"version\":1,\"tweaks\":[]}"), InlineData("{\"app\":\"LagOS\",\"version\":2,\"tweaks\":[]}")]
    public void A_file_that_is_not_ours_is_rejected(string json) => Assert.Throws<FormatException>(() => TweakFile.Read(json));

    [Fact]
    public void The_fastest_dns_only_considers_servers_that_exist_in_the_catalogue() =>
        Assert.All(SystemTweaks.NeutralDns, d => Assert.Contains(d.Value, SystemTweaks.Get(d.Key).Note));

    [Fact]
    public void Presets_only_list_switches_that_exist_and_have_no_warning()
    {
        Assert.All(SystemTweaks.Presets.Values.SelectMany(ids => ids), id => Assert.Null(SystemTweaks.Get(id).Warning));
        Assert.Equal(SystemTweaks.Presets["Mínimo"], SystemTweaks.Preset("minimo"));
        Assert.Null(SystemTweaks.Preset("otro"));
    }

    [Fact]
    public async Task A_preset_the_user_rejects_changes_nothing()
    {
        using var box = new Sandbox();
        var log = new List<string>();
        await Create(box, log, accept: false).PresetCommand.ExecuteAsync("Mínimo");
        Assert.StartsWith("ShowConfirmationAsync", log.Single());
        Assert.Null(box.Registry.Get(SystemTweaks.Get("wpbt").Registry[0].Key, "DisableWpbtExecution"));
    }

    [Fact]
    public async Task The_command_line_applies_a_file_and_rejects_a_missing_one()
    {
        using var box = new Sandbox();
        var path = Path.Combine(box.Folder, "ajustes.json");
        await File.WriteAllTextAsync(path, TweakFile.Write(new[] { "wpbt", "rdpwarning" }));
        var points = Fake<IRestorePointManager>.Create((_, _) => Task.FromResult(new RestorePointInfo(true, "1", "x", DateTime.UtcNow, default, null)));
        var changeLog = Fake<IChangeLogManager>.Create((_, _) => null);

        Assert.Equal(0, await ScheduledJobs.ApplyAsync(path, box.Engine(19045), points, changeLog));
        Assert.Equal(1, box.Registry.Get(SystemTweaks.Get("wpbt").Registry[0].Key, "DisableWpbtExecution"));
        Assert.Equal(1, box.Registry.Get(SystemTweaks.Get("rdpwarning").Registry[1].Key, "RdpLaunchConsentAccepted"));
        Assert.Equal(2, await ScheduledJobs.ApplyAsync(Path.Combine(box.Folder, "no.json"), box.Engine(19045), points, changeLog));

        // No restore point, no changes. The setting only changes in memory.
        using var other = new Sandbox();
        var failing = Fake<IRestorePointManager>.Create((_, _) => Task.FromResult(new RestorePointInfo(false, "", "x", DateTime.UtcNow, default, "no")));
        var settings = WindowsOptimizer.App.Properties.Settings.Default;
        var auto = settings.AutoCreateRestorePoint;
        try
        {
            settings.AutoCreateRestorePoint = true;
            Assert.Equal(1, await ScheduledJobs.ApplyAsync(path, other.Engine(19045), failing, changeLog));
            Assert.Null(other.Registry.Get(SystemTweaks.Get("wpbt").Registry[0].Key, "DisableWpbtExecution"));
        }
        finally { settings.AutoCreateRestorePoint = auto; }
    }

    /// <summary>The real scripts, aimed at a temporary folder.</summary>
    [Fact]
    public async Task Hosts_block_and_locked_folders_apply_and_revert()
    {
        using var box = new Sandbox();
        SystemTweak Aim(string id, string from, string to)
        {
            string[] Fix(IEnumerable<string> lines) => lines.Select(l => l.Replace(from, to)).ToArray();
            var t = SystemTweaks.Get(id);
            var aimed = t with { Apply = Fix(t.Apply), Undo = Fix(t.Undo), Check = Fix(new[] { t.Check! })[0], MinBuild = 0 };
            Assert.All(aimed.Apply.Concat(aimed.Undo).Append(aimed.Check!), l => Assert.DoesNotContain("$env:", l));
            return aimed;
        }

        var hosts = Path.Combine(box.Folder, "hosts");
        var mine = new byte[] { 0x23, 0xF1, 0xC3, 0xB1, 0x0D, 0x0A, 0x31, 0x20, 0x78, 0x0D, 0x0A }; // mixed encodings on purpose
        await File.WriteAllBytesAsync(hosts, mine);
        var adobe = Aim("adobe", @"$env:SystemRoot\System32\drivers\etc\hosts", hosts);
        Assert.Equal((true, ""), await box.Engine().SetAsync(adobe, true));
        Assert.Contains("0.0.0.0 cc-api-data.adobe.io\r\n", await File.ReadAllTextAsync(hosts));
        Assert.Equal((true, ""), await box.Engine().SetAsync(adobe, false));
        Assert.Equal(mine, await File.ReadAllBytesAsync(hosts));
        var marked = new byte[] { 0xEF, 0xBB, 0xBF, 0x23, 0xC3, 0xB1, 0x0D, 0x0A }; // UTF-8 with its mark, which must survive
        await File.WriteAllBytesAsync(hosts, marked);
        Assert.Equal((true, ""), await box.Engine().SetAsync(adobe, true));
        Assert.Equal((true, ""), await box.Engine().SetAsync(adobe, false));
        Assert.Equal(marked, await File.ReadAllBytesAsync(hosts));

        var folder = Path.Combine(box.Folder, "Razer");
        var razer = Aim("razer", @"$env:SystemRoot\Installer\Razer", folder);
        Assert.Equal((true, ""), await box.Engine().SetAsync(razer, true));
        Assert.ThrowsAny<UnauthorizedAccessException>(() => File.WriteAllText(Path.Combine(folder, "setup.exe"), ""));
        Assert.Equal((true, ""), await box.Engine().SetAsync(razer, false));
        Assert.False(Directory.Exists(folder)); // it did not exist before

        var store = Path.Combine(box.Folder, "store.db");
        await File.WriteAllTextAsync(store, "x");
        var search = Aim("nostoresearch", @"$env:LOCALAPPDATA\Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalState\store.db", store);
        Assert.Equal((true, ""), await box.Engine().SetAsync(search, true));
        Assert.ThrowsAny<UnauthorizedAccessException>(() => File.ReadAllText(store));
        Assert.Equal((true, ""), await box.Engine().SetAsync(search, false));
        Assert.Equal("x", await File.ReadAllTextAsync(store));
    }
}
