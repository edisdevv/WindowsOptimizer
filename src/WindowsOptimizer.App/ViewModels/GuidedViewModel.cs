namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

/// <summary>One checkbox. Run returns null when it worked, or the reason it failed.</summary>
public partial class GuidedOption : ObservableObject
{
    public GuidedOption(string title, string description, bool selected, Func<Task<string?>> run, string? warning = null)
    {
        Title = title; Description = description; Run = run; Warning = warning; _isSelected = selected;
    }

    public string Title { get; }
    public string Description { get; }
    public string? Warning { get; }
    public Func<Task<string?>> Run { get; }

    [ObservableProperty] private bool _isSelected;
}

/// <summary>Options are read from the PC the first time the question is shown, so what is already done is left out.</summary>
public sealed class GuidedQuestion
{
    private readonly Func<Task<List<GuidedOption>>> _load;

    public GuidedQuestion(string title, string help, Func<Task<List<GuidedOption>>> load)
    {
        Title = title; Help = help; _load = load;
    }

    public string Title { get; }
    public string Help { get; }
    public List<GuidedOption>? Options { get; private set; }
    public IEnumerable<GuidedOption> Selected => Options?.Where(o => o.IsSelected) ?? Enumerable.Empty<GuidedOption>();

    public async Task LoadAsync() => Options ??= await _load();
}

public enum GuidedStage { Intro, Question, Summary, Done }

public partial class GuidedViewModel : ViewModelBase
{
    private readonly TweakEngine _engine;
    private readonly StartupManager _startup;
    private readonly IServiceManager _services;
    private readonly IRestorePointManager _restorePoints;
    private readonly IChangeLogManager _changeLog;
    private readonly IAdminRightsChecker _admin;
    private readonly IDialogService _dialog;

    private IReadOnlyList<GuidedQuestion> _questions;
    private int _index;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIntro), nameof(IsQuestion), nameof(IsSummary), nameof(IsDone))]
    private GuidedStage _stage = GuidedStage.Intro;

    [ObservableProperty] private GuidedQuestion? _current;
    [ObservableProperty] private IReadOnlyList<GuidedOption> _options = Array.Empty<GuidedOption>();
    [ObservableProperty] private bool _nothingToDo;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private IReadOnlyList<GuidedQuestion> _summary = Array.Empty<GuidedQuestion>();
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _resultText = "";

    public bool IsIntro => Stage == GuidedStage.Intro;
    public bool IsQuestion => Stage == GuidedStage.Question;
    public bool IsSummary => Stage == GuidedStage.Summary;
    public bool IsDone => Stage == GuidedStage.Done;
    public int QuestionCount => _questions.Count;

    public GuidedViewModel(TweakEngine engine, StartupManager startup, IServiceManager services, IRestorePointManager restorePoints,
        IChangeLogManager changeLog, IAdminRightsChecker admin, IDialogService dialog, ILogger<GuidedViewModel> logger) : base(logger)
    {
        _engine = engine;
        _startup = startup;
        _services = services;
        _restorePoints = restorePoints;
        _changeLog = changeLog;
        _admin = admin;
        _dialog = dialog;
        _questions = BuildQuestions();
    }

    private IReadOnlyList<GuidedQuestion> BuildQuestions() => new GuidedQuestion[]
    {
        new("¿Creamos un punto de restauración?", "Si algo no te gusta, podrás volver a como está el equipo ahora desde «Restaurar».",
            () => Task.FromResult(new List<GuidedOption>
            {
                new("Crear un punto de restauración", "Recomendado. Se crea antes que todo lo demás.", true, async () =>
                {
                    var r = await Task.Run(() => _restorePoints.CreateRestorePointAsync("LagOS - Modo guiado"));
                    return r.Success ? null : r.ErrorMessage ?? "Error desconocido.";
                }),
            })),
        new("¿Qué programas no deben abrirse al encender?", "Marca los que quieras quitar del inicio. No se desinstalan y puedes volver a activarlos en «Inicio de Windows».", LoadStartupAsync),
        new("¿Qué apps de Microsoft quieres desinstalar?", "Marca las que no uses. Puedes volver a instalarlas en «Apps de la Tienda».", LoadStoreAppsAsync),
        new("¿Reducimos lo que Windows envía y promociona?", "Menos envío de datos, consejos y anuncios.",
            () => Mix(new[] { "Tareas programadas de telemetría", "Optimización de entrega sin compartir con otros PCs", "Sin consejos ni sugerencias de Windows" }, true, "consumer", "diagdata", "typingdata", "feedback", "wpbt", "devicemetadata", "norecommended", "nostoresearch")),
        new("¿Bloqueamos las apps en segundo plano?", "Ahorra memoria y batería. Las apps de la Tienda no avisarán si están cerradas.",
            () => Mix(new[] { "Bloquear apps en segundo plano" }, false)),
        new("¿Quitamos efectos visuales?", "Windows se ve más simple y responde antes. Se nota sobre todo en equipos modestos.",
            () => Mix(new[] { "Sin transparencias" }, false, "visualfx")),
        new("¿Qué servicios desactivamos?", "Son servicios que LagOS considera prescindibles. Quita la marca si usas alguno. Se reactivan en «Servicios»; la indexación y UCPD, en «Ajustes avanzados».",
            async () => (await LoadServicesAsync()).Concat(await Mix(Array.Empty<string>(), false, "wsearch", "ucpd")).ToList()),
        new("¿Quitamos la IA y los Widgets?", "Copilot, Recall, noticias y resultados web en la búsqueda.",
            async () => (await Mix(Array.Empty<string>(), true, "widgets", "news", "copilot", "recall", "appsai", "edgeai", "searchweb", "highlights", "edgebg"))
                .Concat(await Mix(Array.Empty<string>(), false, "startwebview")).ToList()),
        new("¿Cómo quieres el Explorador?", "Marca lo que te guste.",
            () => Mix(new[] { "Mostrar extensiones de archivo" }, false, "classicmenu", "endtask", "homegallery", "folderdiscovery", "longpaths")),
        new("¿Desactivamos la grabación de juegos?", "Si no grabas partidas con Xbox Game Bar, recuperas algo de rendimiento.",
            () => Mix(new[] { "Sin grabación en segundo plano (Game DVR)" }, true)),
        new("¿Damos prioridad a los juegos?", "Útil si juegas en este equipo.",
            () => Mix(new[] { "Prioridad multimedia para juegos (MMCSS)" }, false)),
        new("¿Usamos el plan de máximo rendimiento?", "Para equipos de sobremesa. En un portátil gasta más batería y calienta más.",
            () => Mix(new[] { "Plan de energía: Máximo rendimiento" }, false)),
        new("¿Quitamos el ahorro de energía de USB y PCIe?", "Ayuda si se te desconectan dispositivos USB.",
            () => Mix(Array.Empty<string>(), false, "devicepower")),
        new("¿Borramos los archivos temporales?", "Temporales, miniaturas y cachés que Windows vuelve a crear solo.",
            () => Task.FromResult(new List<GuidedOption>
            {
                new("Borrar temporales y cachés", "No toca tus documentos ni la Papelera.", true, async () => { await CacheCleaner.CleanAsync(); return null; }),
            })),
        new("¿Quitamos el almacenamiento reservado?", "Windows aparta unos 7 GB para sus actualizaciones. Quitarlo ayuda si tienes poco espacio.",
            () => Mix(Array.Empty<string>(), false, "reservedstorage")),
        new("¿Pausamos Windows Update?", "Solo si tienes un buen motivo.", () => Mix(Array.Empty<string>(), false, "pauseupdates")),
    };

    /// <summary>Profile steps by title plus catalogue tweaks by id. Tweaks already on or not possible here are left out.</summary>
    private async Task<List<GuidedOption>> Mix(string[] steps, bool recommended, params string[] tweakIds)
    {
        var options = steps.Select(OptimizationProfiles.Step).Select(s => new GuidedOption(s.Title, s.Description, recommended, async () =>
        {
            var (ok, output) = await PowerShellRunner.RunAsync(s.Apply);
            return ok ? null : output.Split('\n')[0].Trim();
        })).ToList();

        var tweaks = tweakIds.Select(SystemTweaks.Get).ToList();
        var states = await _engine.ReadAsync(tweaks);
        options.AddRange(tweaks.Where(t => states[t.Id] == TweakState.Off).Select(t =>
            new GuidedOption(t.Title, t.Description, recommended && t.Warning == null, async () =>
            {
                var (ok, message) = await _engine.SetAsync(t, true);
                return ok ? null : message;
            }, t.Warning)));
        return options;
    }

    private Task<List<GuidedOption>> LoadStartupAsync() => Task.Run(() => _startup.GetEntries().Where(e => e.Enabled)
        .Select(e => new GuidedOption(e.Name, $"{e.Source} · {e.Command}", false, () =>
        {
            _startup.SetEnabled(e, false);
            return Task.FromResult<string?>(null);
        })).ToList());

    private async Task<List<GuidedOption>> LoadStoreAppsAsync()
    {
        var installed = await StoreApps.GetInstalledAsync();
        return StoreApps.All.Where(a => installed.Contains(a.PackageId)).Select(a => new GuidedOption(a.Name, a.Description, a.Recommended, async () =>
            (await StoreApps.RemoveAsync(new[] { a })).Count == 0 ? null : "Windows no dejó quitarla.", a.Warning)).ToList();
    }

    private async Task<List<GuidedOption>> LoadServicesAsync()
    {
        var all = await _services.GetAllServicesAsync();
        return ChangeSafety.UnnecessaryServices(all).Where(s => s.CanBeModified).Select(s => new GuidedOption(s.DisplayName, s.Description, true, async () =>
        {
            var (done, _) = await ChangeSafety.DisableServicesAsync(_services, _changeLog, new[] { s });
            return done == 1 ? null : "Windows no dejó desactivarlo.";
        })).ToList();
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        if (!await ChangeSafety.EnsureAdminAsync(_admin, _dialog)) return;
        _questions = BuildQuestions();
        await ShowAsync(0);
    }

    [RelayCommand]
    private Task NextAsync() => ShowAsync(_index + 1);

    [RelayCommand]
    private Task SkipAsync()
    {
        foreach (var o in Options) o.IsSelected = false;
        return NextAsync();
    }

    [RelayCommand]
    private Task BackAsync() => Stage == GuidedStage.Summary ? ShowAsync(_questions.Count - 1) : ShowAsync(_index - 1);

    [RelayCommand]
    private void Restart() => Stage = GuidedStage.Intro;

    private async Task ShowAsync(int index)
    {
        if (index < 0) { Stage = GuidedStage.Intro; return; }
        if (index >= _questions.Count)
        {
            Summary = _questions.Where(q => q.Selected.Any()).ToList();
            HasSelection = Summary.Count > 0;
            Stage = GuidedStage.Summary;
            return;
        }

        var question = _questions[index];
        SetBusy(true, "Mirando cómo está tu equipo...");
        try { await question.LoadAsync(); }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Guided question failed: {Question}", question.Title);
            await _dialog.ShowErrorAsync("No se pudo leer el equipo", ex.Message);
        }
        finally { SetBusy(false); }

        _index = index;
        Current = question;
        Options = question.Options ?? new List<GuidedOption>();
        NothingToDo = Options.Count == 0;
        ProgressText = $"Pregunta {index + 1} de {_questions.Count}";
        Progress = 100.0 * (index + 1) / _questions.Count;
        Stage = GuidedStage.Question;
    }

    public bool HasPendingAnswers => Stage is GuidedStage.Question or GuidedStage.Summary && _questions.Any(q => q.Selected.Any());

    /// <summary>For callers outside the page: the summary may not have been shown yet, so it names what will change.</summary>
    public async Task ConfirmAndApplyAsync()
    {
        var names = string.Join("\n", _questions.SelectMany(q => q.Selected).Select(o => $"• {o.Title}"));
        if (await _dialog.ShowConfirmationAsync("Modo guiado", $"Se aplicará lo que has marcado hasta ahora:\n\n{names}", "Aplicar", "Cancelar"))
            await ApplyAsync();
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        var chosen = _questions.SelectMany(q => q.Selected).ToList();
        var failures = new List<string>();
        var done = 0;
        try
        {
            for (var i = 0; i < chosen.Count; i++)
            {
                var option = chosen[i];
                SetBusy(true, $"Aplicando {i + 1} de {chosen.Count}: {option.Title}...");
                string? error;
                try { error = await option.Run(); }
                catch (Exception ex) { Logger.LogError(ex, "Guided option failed: {Option}", option.Title); error = ex.Message; }

                await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, option.Title, "Guided", "Aplicado (modo guiado)", error == null, error);
                if (error == null) { done++; continue; }
                failures.Add($"• {option.Title}: {error}");

                // The restore point is the safety net: without it, ask before touching anything else.
                if (i == 0 && _questions[0].Selected.Contains(option) &&
                    !await _dialog.ShowConfirmationAsync("Punto de restauración no creado", $"{error}\n\n¿Continuar sin punto de restauración?", "Continuar", "Cancelar"))
                    return;
            }
        }
        finally { SetBusy(false); }

        ResultText = $"Cambios aplicados: {done} de {chosen.Count}." +
                     (failures.Count > 0 ? "\n\nNo se pudieron aplicar:\n" + string.Join("\n", failures) : "") +
                     "\n\nReinicia el equipo para que todo haga efecto.";
        Stage = GuidedStage.Done;
    }
}
