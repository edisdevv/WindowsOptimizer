namespace WindowsOptimizer.Tests;

using System.IO;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Services;
using Xunit;

/// <summary>Redirects HKLM and HKCU under a throwaway key, so no test changes the real Windows settings.</summary>
public sealed class Sandbox : IDisposable
{
    private readonly string _root = $@"Software\LagOSTests\{Guid.NewGuid():N}";
    public string Folder { get; } = Directory.CreateTempSubdirectory("lagos-tests").FullName;
    /// <summary>What Windows or the user do: nothing is written down. LagOS uses <see cref="AppRegistry"/>.</summary>
    public RegistryPath Registry { get; }
    public ChangeJournal Journal { get; }
    public RegistryPath AppRegistry { get; }

    public Sandbox()
    {
        Registry = new RegistryPath(_root);
        Journal = new ChangeJournal(Path.Combine(Folder, "originals.json"));
        AppRegistry = new RegistryPath(_root, Journal);
    }

    public TweakEngine Engine(int build = 26200, bool modernStandby = true) => new(AppRegistry, Journal, build, modernStandby);

    public void Dispose()
    {
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(_root, false);
        Directory.Delete(Folder, true);
    }
}

public class TweakTests
{
    public static IEnumerable<object[]> RegistryTweaks => SystemTweaks.Every.Where(t => t.Registry.Length > 0).Select(t => new object[] { t.Id });

    /// <summary>Only the registry half: the PowerShell half would act on the real PC.</summary>
    private static SystemTweak RegistryOnly(string id) =>
        SystemTweaks.Get(id) with { Apply = Array.Empty<string>(), Undo = Array.Empty<string>(), Check = null, MinBuild = 0, MaxBuild = int.MaxValue };

    [Theory, MemberData(nameof(RegistryTweaks))]
    public async Task Turning_on_and_off_puts_back_exactly_what_was_there(string id)
    {
        using var box = new Sandbox();
        var tweak = RegistryOnly(id);
        // Odd values are missing, even ones hold something unusual the user had set
        for (var i = 0; i < tweak.Registry.Length; i++)
            if (i % 2 == 0) box.Registry.Set(tweak.Registry[i].Key, tweak.Registry[i].Name, tweak.Registry[i].On is int ? 77 : tweak.Registry[i].On is byte[] ? new byte[] { 1, 2 } : "previo");
        var before = tweak.Registry.Select(v => box.Registry.Get(v.Key, v.Name)).ToList();

        Assert.Equal(TweakState.Off, (await box.Engine().ReadAsync(new[] { tweak }))[id]);
        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, true));
        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, true)); // applying twice must not lose the original
        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, false)); // a new engine: the originals survive a restart
        Assert.Equal(before, tweak.Registry.Select(v => box.Registry.Get(v.Key, v.Name)).ToList());
    }

    [Theory, MemberData(nameof(RegistryTweaks))]
    public async Task A_tweak_that_was_already_on_goes_to_the_Windows_default(string id)
    {
        using var box = new Sandbox();
        var tweak = RegistryOnly(id);
        foreach (var v in tweak.Registry) box.Registry.Set(v.Key, v.Name, v.On);

        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, false));
        foreach (var v in tweak.Registry) Assert.Equal(v.Off, box.Registry.Get(v.Key, v.Name));
    }

    [Fact]
    public async Task A_missing_driver_is_never_created()
    {
        using var box = new Sandbox();
        var (ok, _) = await box.Engine().SetAsync(SystemTweaks.Get("drv-peauth"), true);
        Assert.False(ok);
        Assert.Null(box.Registry.Open(@"HKLM\SYSTEM\CurrentControlSet\Services\PEAUTH"));
    }

    [Fact]
    public async Task Windows_11_only_tweaks_are_unavailable_on_Windows_10_and_the_other_way_round()
    {
        using var box = new Sandbox();
        var both = new[] { SystemTweaks.Get("widgets"), SystemTweaks.Get("news") };
        var on10 = await box.Engine(19045).ReadAsync(both);
        var on11 = await box.Engine(26100).ReadAsync(both);
        Assert.Equal((TweakState.Unavailable, TweakState.Off), (on10["widgets"], on10["news"]));
        Assert.Equal((TweakState.Off, TweakState.Unavailable), (on11["widgets"], on11["news"]));
    }

    [Fact]
    public async Task S3_can_still_be_turned_off_once_Windows_stops_reporting_modern_standby()
    {
        using var box = new Sandbox();
        var s3 = SystemTweaks.Get("s3sleep");
        Assert.False((await box.Engine(modernStandby: false).SetAsync(s3, true)).Ok);
        Assert.Equal((true, ""), await box.Engine().SetAsync(s3, true));
        var rebooted = box.Engine(modernStandby: false);
        Assert.Equal(TweakState.On, (await rebooted.ReadAsync(new[] { s3 }))["s3sleep"]);
        Assert.Equal((true, ""), await rebooted.SetAsync(s3, false));
        Assert.Null(box.Registry.Get(s3.Registry[0].Key, s3.Registry[0].Name));
    }

    [Fact]
    public async Task A_value_the_user_already_had_survives_turning_the_tweak_off()
    {
        using var box = new Sandbox();
        var numlock = SystemTweaks.Get("numlock");
        var mine = numlock.Registry[1];
        box.Registry.Set(mine.Key, mine.Name, "2"); // half of the tweak was already on
        Assert.Equal((true, ""), await box.Engine().SetAsync(numlock, true));
        Assert.Equal((true, ""), await box.Engine().SetAsync(numlock, false));
        Assert.Equal("2", box.Registry.Get(mine.Key, mine.Name));
    }

    [Fact]
    public async Task A_failing_command_is_reported()
    {
        using var box = new Sandbox();
        var tweak = new SystemTweak("x", "g", "t", "d") { Apply = new[] { "throw 'boom'" }, Check = "$false" };
        var (ok, message) = await box.Engine().SetAsync(tweak, true);
        Assert.False(ok);
        Assert.Contains("boom", message);
        // The command "works" but Windows did not change
        Assert.False((await box.Engine().SetAsync(tweak with { Apply = new[] { "$null = 1" } }, true)).Ok);
    }

    [Fact]
    public async Task Checks_read_the_real_PC_without_changing_it()
    {
        using var box = new Sandbox();
        var states = await new TweakEngine(new RegistryPath(), box.Journal).ReadAsync(SystemTweaks.Every);
        Assert.Equal(SystemTweaks.Every.Count, states.Count);
    }

    [Fact]
    public void Ids_are_unique_and_guided_steps_exist()
    {
        Assert.Equal(SystemTweaks.Every.Count, SystemTweaks.Every.Select(t => t.Id).Distinct().Count());
        Assert.Equal(StoreApps.All.Count, StoreApps.All.Select(a => a.PackageId).Distinct().Count());
    }

    [Fact]
    public async Task Every_PowerShell_line_parses()
    {
        var lines = SystemTweaks.Every.SelectMany(t => t.Apply.Concat(t.Undo).Append(t.Check ?? "1"))
            .Concat(StoreApps.RemovalScript(StoreApps.All)).Append(SystemTweaks.FeaturesPrelude).Append(SystemTweaks.NetworkPrelude).Append(SystemTweaks.TasksPrelude).ToList();
        using var box = new Sandbox();
        var files = lines.Select((l, i) => { var f = Path.Combine(box.Folder, $"{i}.ps1"); File.WriteAllText(f, l, new System.Text.UTF8Encoding(true)); return f; }).ToList();
        var (ok, output) = await PowerShellRunner.RunAsync(new[]
        {
            $"foreach ($f in Get-ChildItem '{box.Folder}\\*.ps1') {{ $e = $null; [void][Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$e); if ($e) {{ \"$($f.Name): $($e[0].Message)\" }} }}; $null = 0",
        });
        Assert.True(ok, output);
        Assert.Equal("", output);
    }

    [Fact]
    public async Task PowerShell_profile_keeps_what_the_user_wrote()
    {
        using var box = new Sandbox();
        var file = Path.Combine(box.Folder, "profile.ps1");
        const string mine = "# mi perfil con ñ\r\nSet-Alias ll ls\r\n";
        await File.WriteAllTextAsync(file, mine);

        // Same script, aimed at a test file; the first line would install PowerShell 7
        string[] Aim(IEnumerable<string> l) => l.Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"\$f = Join-Path \(.*?'\)?\) '.*?'", $"$f = '{file}'")).ToArray();
        var t = SystemTweaks.Get("psprofile");
        var tweak = t with { Apply = Aim(t.Apply.Skip(1)), Undo = Aim(t.Undo), Check = Aim(new[] { t.Check! })[0] };
        Assert.All(tweak.Undo, l => Assert.Contains(file, l));

        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, true));
        Assert.StartsWith(mine, await File.ReadAllTextAsync(file));
        Assert.Contains("function which", await File.ReadAllTextAsync(file));
        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, false));
        Assert.Equal(mine, await File.ReadAllTextAsync(file));
    }

    [Theory, InlineData("latin1", false), InlineData("utf8", false), InlineData("utf8", true), InlineData("utf16", true)]
    public async Task The_profile_tweak_keeps_the_encoding_byte_for_byte(string encoding, bool bom)
    {
        using var box = new Sandbox();
        var file = Path.Combine(box.Folder, "profile.ps1");
        System.Text.Encoding e = encoding == "latin1" ? System.Text.Encoding.Latin1 : encoding == "utf16" ? new System.Text.UnicodeEncoding(false, bom) : new System.Text.UTF8Encoding(bom);
        var mine = e.GetPreamble().Concat(e.GetBytes("# años\r\nSet-Alias ll ls  \r\n\r\n")).ToArray();
        await File.WriteAllBytesAsync(file, mine);
        string[] Aim(IEnumerable<string> l) => l.Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"\$f = Join-Path \(.*?'\)?\) '.*?'", $"$f = '{file}'")).ToArray();
        var t = SystemTweaks.Get("psprofile");
        var tweak = t with { Apply = Aim(t.Apply.Skip(1)), Undo = Aim(t.Undo), Check = Aim(new[] { t.Check! })[0] };
        Assert.All(tweak.Undo.Append(tweak.Apply[0]).Append(tweak.Check!), l => Assert.Contains(file, l));

        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, true));
        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, false));
        Assert.Equal(mine, await File.ReadAllBytesAsync(file));
    }
}

public class StartupTests
{
    [Fact]
    public void Lists_every_source_and_switches_like_Task_Manager()
    {
        using var box = new Sandbox();
        const string cur = @"Software\Microsoft\Windows\CurrentVersion";
        const string store = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\Contoso.Chat_abc\Start";
        box.Registry.Set($@"HKCU\{cur}\Run", "User", "user.exe");
        box.Registry.Set($@"HKLM\{cur}\Run", "Machine", "machine.exe");
        box.Registry.Set(@"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Old", "old.exe");
        box.Registry.Set($@"HKCU\{cur}\Explorer\StartupApproved\Run", "User", new byte[] { 3, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1 });
        box.Registry.Set(store, "State", 2);
        File.WriteAllText(Path.Combine(box.Folder, "Link.lnk"), "");
        File.WriteAllText(Path.Combine(box.Folder, "desktop.ini"), "");
        var manager = new StartupManager(box.Registry, box.Folder, Path.Combine(box.Folder, "none"));

        var entries = manager.GetEntries();
        Assert.Equal(new[] { "Chat", "Link", "Machine", "Old", "User" }, entries.Select(e => e.Name));
        Assert.Equal(new[] { true, true, true, true, false }, entries.Select(e => e.Enabled));

        foreach (var e in entries) manager.SetEnabled(e, !e.Enabled);
        Assert.Equal(new[] { false, false, false, false, true }, manager.GetEntries().Select(e => e.Enabled));
        Assert.Equal(12, ((byte[])box.Registry.Get($@"HKLM\{cur}\Explorer\StartupApproved\Run32", "Old")!).Length);
        Assert.Equal(1, box.Registry.Get(store, "State"));
        Assert.Equal("old.exe", box.Registry.Get(@"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Old")); // never deleted
    }
}
