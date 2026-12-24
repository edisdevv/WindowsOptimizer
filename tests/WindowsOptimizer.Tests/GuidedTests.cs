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
    private static GuidedViewModel Create(Sandbox box, List<string> log, bool admin = true, bool pointWorks = true, bool continueAnyway = false, IDialogService? dialog = null) => new(
        box.Engine(19045), new StartupManager(box.AppRegistry, "none", "none"),
        Fake<IServiceManager>.Create((name, _) => name == "GetAllServicesAsync" ? Task.FromResult<IReadOnlyList<ServiceInfo>>(Array.Empty<ServiceInfo>()) : null),
        Fake<IRestorePointManager>.Create((name, a) =>
        {
            if (name != "CreateRestorePointAsync") return null;
            log.Add("restore point");
            return Task.FromResult(new RestorePointInfo(pointWorks, "1", "x", DateTime.UtcNow, default, pointWorks ? null : "sin espacio"));
        }),
        Fake<IChangeLogManager>.Create((_, a) => { if (a.FirstOrDefault() is ChangeLogEntry e) log.Add($"{e.TargetName}: {e.WasSuccessful}"); return null; }),
        Fake<IAdminRightsChecker>.Create((name, _) => name == "IsRunningAsAdmin" ? admin : null),
        dialog ?? Fake<IDialogService>.Create((name, _) => name == "ShowConfirmationAsync" ? Task.FromResult(continueAnyway) : null),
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

    /// <summary>
    /// Says yes ONLY to "Modo guiado" (it writes to the sandbox). Yes to any other question would act on the real PC:
    /// restart it, uninstall apps or write to the user's data folder.
    /// </summary>
    private static IDialogService OnlyGuided(Action<string> asked) => Fake<IDialogService>.Create((name, a) =>
    {
        if (name != "ShowConfirmationAsync") return null;
        var title = (string)a[0]!;
        asked(title);
        return Task.FromResult(title == "Modo guiado");
    });

    private static ServiceInfo Service(string name, ServiceStartupType startup) =>
        new(name, name, "", ServiceStatus.Stopped, startup, ServiceOptimizationCategory.SafeToDisable, default, "", false, true);

    private static (MainViewModel Main, ServicesViewModel Services, StoreAppsViewModel Store) CreateMain(GuidedViewModel guided, IDialogService dialog)
    {
        var admin = Fake<IAdminRightsChecker>.Create((name, _) => name == "IsRunningAsAdmin" ? true : null);
        var log = Fake<IChangeLogManager>.Create((_, _) => null);
        IReadOnlyList<ServiceInfo> onPc = new[] { Service("Fax", ServiceStartupType.Manual), Service("MapsBroker", ServiceStartupType.Disabled) };
        var services = new ServicesViewModel(Fake<IServiceManager>.Create((name, _) => name == "GetAllServicesAsync" ? Task.FromResult(onPc) : null), log,
            Fake<IRestorePointManager>.Create((_, _) => null), admin, dialog, NullLogger<ServicesViewModel>.Instance);
        var store = new StoreAppsViewModel(log, admin, dialog, NullLogger<StoreAppsViewModel>.Instance);
        var main = new MainViewModel(Fake<INavigationService>.Create((_, _) => null), Fake<IThemeService>.Create((_, _) => null),
            dialog, admin, guided, services, store, new ToolsViewModel(null!, log, dialog, NullLogger<ToolsViewModel>.Instance), NullLogger<MainViewModel>.Instance);
        return (main, services, store);
    }

    [Fact]
    public async Task Apply_and_restart_asks_for_every_pending_change_and_restarts_last()
    {
        using var box = new Sandbox();
        var asked = new List<string>();
        object? feedsAtRestart = null;
        var dialog = OnlyGuided(title =>
        {
            asked.Add(title);
            if (title == "Reiniciar el equipo") feedsAtRestart = box.Registry.Get(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds");
        });
        var guided = await AnswerAsync(box, Create(box, new(), dialog: dialog));
        var (main, services, store) = CreateMain(guided, dialog);
        services.Candidates.Add(new CandidateItem(Service("Fax", ServiceStartupType.Manual), true, () => { }));
        store.Installed = new[] { new StoreAppRow(StoreApps.All[0]) { IsSelected = true } };

        await main.ApplyAndRestartCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "Modo guiado", "Desactivar servicios", "Quitar apps", "Reiniciar el equipo" }, asked);
        Assert.Equal(0, feedsAtRestart);
    }

    [Fact]
    public async Task Apply_and_restart_waits_for_a_busy_page()
    {
        using var box = new Sandbox();
        var asked = new List<string>();
        var dialog = OnlyGuided(asked.Add);
        var (main, services, store) = CreateMain(Create(box, new(), dialog: dialog), dialog);
        // Ticked while it was still enabled; another page has disabled it since.
        services.Candidates.Add(new CandidateItem(Service("MapsBroker", ServiceStartupType.Manual), true, () => { }));

        store.IsBusy = true;
        var run = main.ApplyAndRestartCommand.ExecuteAsync(null);
        await Task.Delay(300);
        Assert.Empty(asked);
        store.IsBusy = false;
        await run;

        Assert.Equal(new[] { "Reiniciar el equipo" }, asked);
    }

    [Fact]
    public async Task Startup_question_also_lists_programs_already_off_but_they_cannot_be_marked()
    {
        using var box = new Sandbox();
        box.Registry.Set(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "Chat", "chat.exe");
        var startup = new StartupManager(box.Registry, "none", "none");
        startup.SetEnabled(startup.GetEntries().Single(), false);

        var vm = Create(box, new());
        await vm.StartCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);

        var option = Assert.Single(vm.Options);
        Assert.Equal("Chat", option.Title);
        Assert.False(option.CanSelect);
        Assert.False(option.IsSelected);
        Assert.True(vm.NothingToDo);
    }

    /// <summary>Only switches without commands: those write to the sandbox, the rest would act on the real PC.</summary>
    [Fact]
    public async Task Every_question_applies_its_switches_and_then_shows_them_as_done()
    {
        var safe = SystemTweaks.Every.Where(t => t.Apply.Length == 0).Select(t => t.Title).ToHashSet();
        using var box = new Sandbox();
        var vm = Create(box, new());
        await vm.StartCommand.ExecuteAsync(null);
        var marked = new List<string>();
        for (var i = 0; i < vm.QuestionCount; i++)
        {
            foreach (var o in vm.Options)
            {
                o.IsSelected = o.CanSelect && safe.Contains(o.Title);
                if (o.IsSelected) marked.Add(o.Title);
            }
            await vm.NextCommand.ExecuteAsync(null);
        }
        Assert.True(marked.Count > 10);
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.StartsWith($"Cambios aplicados: {marked.Count} de {marked.Count}.", vm.ResultText);

        await vm.StartCommand.ExecuteAsync(null);
        var done = new List<string>();
        for (var i = 0; i < vm.QuestionCount; i++)
        {
            done.AddRange(vm.Options.Where(o => !o.CanSelect && !o.IsSelected).Select(o => o.Title));
            await vm.NextCommand.ExecuteAsync(null);
        }
        Assert.Empty(marked.Except(done));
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
