namespace WindowsOptimizer.Tests;

using System.IO;
using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using Xunit;

/// <summary>Answers any interface call with the given function, so only the calls that matter need code.</summary>
public class Fake<T> : DispatchProxy where T : class
{
    private Func<string, object?[], object?> _answer = (_, _) => null;

    public static T Create(Func<string, object?[], object?> answer)
    {
        var proxy = Create<T, Fake<T>>();
        ((Fake<T>)(object)proxy)._answer = answer;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        _answer(method!.Name, args ?? Array.Empty<object?>()) ?? (method.ReturnType == typeof(Task) ? Task.CompletedTask : null);
}

public class GuidedTests
{
    private static GuidedViewModel Create(Sandbox box, List<string> log, bool admin = true, bool pointWorks = true, bool continueAnyway = false) => new(
        box.Engine(19045), new StartupManager(box.Registry, "none", "none"),
        Fake<IServiceManager>.Create((name, _) => name == "GetAllServicesAsync" ? Task.FromResult<IReadOnlyList<ServiceInfo>>(Array.Empty<ServiceInfo>()) : null),
        Fake<IRestorePointManager>.Create((name, a) =>
        {
            if (name != "CreateRestorePointAsync") return null;
            log.Add("restore point");
            return Task.FromResult(new RestorePointInfo(pointWorks, "1", "x", DateTime.UtcNow, default, pointWorks ? null : "sin espacio"));
        }),
        Fake<IChangeLogManager>.Create((_, a) => { if (a.FirstOrDefault() is ChangeLogEntry e) log.Add($"{e.TargetName}: {e.WasSuccessful}"); return null; }),
        Fake<IAdminRightsChecker>.Create((name, _) => name == "IsRunningAsAdmin" ? admin : null),
        Fake<IDialogService>.Create((name, _) => name == "ShowConfirmationAsync" ? Task.FromResult(continueAnyway) : null),
        NullLogger<GuidedViewModel>.Instance);

    /// <summary>Walks to the summary leaving only the restore point, one startup program and one registry tweak marked.</summary>
    private static async Task<GuidedViewModel> AnswerAsync(Sandbox box, GuidedViewModel vm)
    {
        const string cur = @"Software\Microsoft\Windows\CurrentVersion";
        box.Registry.Set($@"HKCU\{cur}\Run", "Chat", "chat.exe");
        await vm.StartCommand.ExecuteAsync(null);
        var keep = new[] { "Crear un punto de restauración", "Chat", "Quitar Noticias e intereses" };
        for (var i = 0; i < vm.QuestionCount; i++)
        {
            Assert.Equal(GuidedStage.Question, vm.Stage);
            foreach (var o in vm.Options) o.IsSelected = keep.Contains(o.Title);
            await vm.NextCommand.ExecuteAsync(null);
        }
        Assert.Equal(GuidedStage.Summary, vm.Stage);
        Assert.Equal(keep, vm.Summary.SelectMany(q => q.Selected).Select(o => o.Title));
        return vm;
    }

    [Fact]
    public async Task Applies_only_what_was_chosen_and_the_restore_point_goes_first()
    {
        using var box = new Sandbox();
        var log = new List<string>();
        var vm = await AnswerAsync(box, Create(box, log));
        Assert.Empty(log); // nothing changes before the summary is accepted

        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(GuidedStage.Done, vm.Stage);
        Assert.StartsWith("Cambios aplicados: 3 de 3.", vm.ResultText);
        Assert.Equal("restore point", log[0]);
        Assert.False(new StartupManager(box.Registry, "none", "none").GetEntries().Single().Enabled);
        Assert.Equal(0, box.Registry.Get(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds"));
    }

    [Fact]
    public async Task Without_a_restore_point_it_stops_unless_the_user_accepts()
    {
        using var box = new Sandbox();
        var vm = await AnswerAsync(box, Create(box, new(), pointWorks: false));
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(GuidedStage.Summary, vm.Stage);
        Assert.Null(box.Registry.Get(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds"));
    }

    [Fact]
    public async Task Does_not_start_without_admin()
    {
        using var box = new Sandbox();
        var vm = Create(box, new(), admin: false);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal(GuidedStage.Intro, vm.Stage);
    }
}
