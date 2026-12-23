namespace WindowsOptimizer.Tests;

using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;
using Xunit;

public class UndoTests
{
    /// <summary>No test may touch the user's list of disabled services nor show a Windows notification.</summary>
    [ModuleInitializer]
    internal static void KeepAwayFromTheRealPC()
    {
        DisabledServicesStore.FilePath = Path.Combine(Path.GetTempPath(), $"lagos-tests-{Environment.ProcessId}", "disabled-services.json");
        Toast.Sender = (_, _) => { };
    }

    private const string Mouse = @"HKCU\Control Panel\Mouse", Fax = @"HKLM\SYSTEM\CurrentControlSet\Services\Fax";

    private static PrivacyManager Privacy(Sandbox box)
    {
        var admin = Fake<IAdminRightsChecker>.Create((name, _) => name == "IsRunningAsAdmin" ? true : null);
        return new(NullLogger<PrivacyManager>.Instance, admin, new SystemInfoProvider(NullLogger<SystemInfoProvider>.Instance, admin), box.AppRegistry, box.Journal);
    }

    private static AppliedChanges Changes(Sandbox box, List<string>? services = null) => new(box.Journal, box.AppRegistry, box.Engine(), Fake<IServiceManager>.Create((name, a) =>
        {
            services?.Add(name);
            return Task.FromResult(new ServiceOperationResult(true, "Fax", ""));
        }), Privacy(box), Fake<IChangeLogManager>.Create((_, _) => null));

    private static void DisableFax(Sandbox box)
    {
        box.Registry.Set(Fax, "Start", 4);
        DisabledServicesStore.Add(new DisabledServiceRecord("Fax", "Fax", "", ServiceStartupType.Manual, ServiceStatus.Stopped, DateTime.UtcNow));
    }

    [Fact]
    public async Task Undo_all_puts_back_what_the_user_had()
    {
        using var box = new Sandbox();
        box.Registry.Set(Mouse, "MouseSpeed", "2"); // not the Windows default
        box.Registry.Set(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "Chat", "chat.exe");
        DisableFax(box);
        await box.Engine().SetAsync(SystemTweaks.Get("mouseaccel"), true);
        await Privacy(box).SetPrivacySettingAsync("AdvertisingId", false);
        var startup = new StartupManager(box.AppRegistry, "none", "none");
        startup.SetEnabled(startup.GetEntries().Single(), false);

        var services = new List<string>();
        var changes = Changes(box, services).Read();
        Assert.Equal(new[] { "Chat", "Fax", "ID de publicidad", "Sin aceleración del ratón" }, changes.Select(c => c.Name).Order());
        foreach (var change in changes) Assert.Null(await change.Undo());

        Assert.Equal(("2", null), (box.Registry.Get(Mouse, "MouseSpeed"), box.Registry.Get(Mouse, "MouseThreshold1")));
        Assert.Null(box.Registry.Get(@"HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"));
        Assert.True(startup.GetEntries().Single().Enabled);
        Assert.Contains("RestoreServiceAsync", services);
        Assert.Empty(box.Journal.Read());
        Assert.Empty(DisabledServicesStore.Load());
    }

    [Fact]
    public async Task Turning_something_back_on_leaves_nothing_to_undo()
    {
        using var box = new Sandbox();
        box.Registry.Set(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "Chat", "chat.exe");
        var startup = new StartupManager(box.AppRegistry, "none", "none");
        startup.SetEnabled(startup.GetEntries().Single(), false);
        startup.SetEnabled(startup.GetEntries().Single(), true);
        await Privacy(box).SetPrivacySettingAsync("AdvertisingId", false);
        await Privacy(box).SetPrivacySettingAsync("AdvertisingId", true);
        Assert.True(startup.GetEntries().Single().Enabled);
        Assert.Empty(box.Journal.Read());
    }

    /// <summary>A switch that is a file: on = it exists.</summary>
    private static SystemTweak FileSwitch(string file, string? slot = null) => new("x", "g", "t", "d")
    {
        Slot = slot,
        Apply = new[] { $"Set-Content '{file}' 'x'" },
        Undo = new[] { $"Remove-Item '{file}'" },
        Check = $"Test-Path '{file}'",
    };

    [Theory, InlineData(false), InlineData(true)]
    public async Task A_command_switch_goes_back_to_the_state_it_had(bool wasOn)
    {
        using var box = new Sandbox();
        var file = Path.Combine(box.Folder, "switch.txt");
        if (wasOn) File.WriteAllText(file, "x");
        var tweak = FileSwitch(file);
        Assert.Equal((true, ""), await box.Engine().SetAsync(tweak, !wasOn));
        Assert.True(box.Engine().IsChanged(tweak));
        Assert.Equal((true, ""), await box.Engine().RestoreAsync(tweak));
        Assert.Equal(wasOn, File.Exists(file));
        Assert.False(box.Engine().IsChanged(tweak));
    }

    [Fact]
    public async Task A_DNS_or_plan_the_user_chose_later_is_left_alone()
    {
        using var box = new Sandbox();
        var file = Path.Combine(box.Folder, "switch.txt");
        var tweak = FileSwitch(file, "dns") with { Undo = new[] { "throw 'not ours any more'" } };
        await box.Engine().SetAsync(tweak, true);
        File.Delete(file);
        Assert.Equal((true, ""), await box.Engine().RestoreAsync(tweak));
        Assert.Empty(box.Journal.Read());
    }

    [Fact]
    public async Task After_a_big_update_only_what_Windows_changed_is_applied_again()
    {
        using var box = new Sandbox();
        DisableFax(box);
        await box.Engine().SetAsync(SystemTweaks.Get("mouseaccel"), true);
        await box.Engine().SetAsync(SystemTweaks.Get("fileext"), true);
        var fileext = SystemTweaks.Get("fileext").Registry[0];
        var points = 0;
        Task Point() { points++; return Task.CompletedTask; }

        Assert.Empty((await Changes(box).ReapplyAsync(19045, Point)).Done); // first run: only takes note
        box.Registry.Set(fileext.Key, fileext.Name, 1); // the user prefers it hidden again
        Assert.Empty((await Changes(box).ReapplyAsync(19045, Point)).Done);
        Assert.Equal(0, points);

        box.Registry.Set(Mouse, "MouseSpeed", "1"); // the update undoes both
        box.Registry.Set(Fax, "Start", 3);
        var services = new List<string>();
        var (done, failed) = await Changes(box, services).ReapplyAsync(26200, Point);
        Assert.Equal(new[] { "Fax", "Sin aceleración del ratón" }, done.Order());
        Assert.Empty(failed);
        Assert.Equal((1, "0", 1), (points, box.Registry.Get(Mouse, "MouseSpeed"), box.Registry.Get(fileext.Key, fileext.Name)));
        Assert.Contains("SetStartupTypeAsync", services);
        Assert.Empty((await Changes(box).ReapplyAsync(26200, Point)).Failed);
        DisabledServicesStore.Remove("Fax");
    }
}
