namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Globalization;
using System.IO;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public partial class TweakRow : ObservableObject
{
    public TweakRow(SystemTweak tweak, string? unavailable)
    {
        Tweak = tweak;
        _isAvailable = unavailable == null;
        _note = unavailable ?? tweak.Note;
    }

    public SystemTweak Tweak { get; }
    public string Title => Tweak.Title;
    public string Description => Tweak.Description;

    [ObservableProperty] private string? _note;
    [ObservableProperty] private bool _isAvailable;

    public bool IsOn { get; private set; }

    /// <summary>Notifies even when nothing changed, so a switch the user cancelled snaps back.</summary>
    public void Show(bool on) { IsOn = on; OnPropertyChanged(nameof(IsOn)); }
}

public sealed record TweakGroup(string Name, IReadOnlyList<TweakRow> Rows);

public partial class TweaksViewModel : ViewModelBase
{
    public const string AllGroups = "Todos";

    private readonly TweakEngine _engine;
    private readonly IRestorePointManager _restorePoints;
    private readonly IChangeLogManager _changeLog;
    private readonly IAdminRightsChecker _admin;
    private readonly IDialogService _dialog;
    private readonly IReadOnlyList<TweakGroup> _all;

    public IReadOnlyList<string> GroupNames { get; }

    [ObservableProperty] private string _selectedGroup = AllGroups;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _showCommands;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NothingFound))] private IReadOnlyList<TweakGroup> _groups;
    public bool NothingFound => Groups.Count == 0;

    public TweaksViewModel(TweakEngine engine, IRestorePointManager restorePoints, IChangeLogManager changeLog, IAdminRightsChecker admin, IDialogService dialog,
        ILogger<TweaksViewModel> logger) : base(logger)
    {
        _engine = engine;
        _restorePoints = restorePoints;
        _changeLog = changeLog;
        _admin = admin;
        _dialog = dialog;
        _all = SystemTweaks.All.GroupBy(t => t.Group)
            .Select(g => new TweakGroup(g.Key, g.Select(t => new TweakRow(t, engine.UnavailableReason(t))).ToList())).ToList();
        _groups = _all;
        GroupNames = _all.Select(g => g.Name).Prepend(AllGroups).ToList();
    }

    partial void OnSelectedGroupChanged(string value) => Filter();
    partial void OnSearchTextChanged(string value) => Filter();

    private void Filter()
    {
        var words = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Groups = _all.Where(g => SelectedGroup == AllGroups || g.Name == SelectedGroup)
            .Select(g => words.Length == 0 ? g : new TweakGroup(g.Name, g.Rows.Where(r => Matches($"{g.Name} {r.Title} {r.Description} {Lang.T(g.Name)} {Lang.T(r.Title)} {Lang.T(r.Description)}", words)).ToList()))
            .Where(g => g.Rows.Count > 0).ToList();
    }

    /// <summary>Every word must appear, in any order and with or without accents.</summary>
    private static bool Matches(string text, string[] words) => words.All(w =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, w, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

    /// <summary>Reads the real state of every switch.</summary>
    public async Task RefreshAsync()
    {
        if (IsBusy) return;
        SetBusy(true, "Leyendo cómo está cada ajuste...");
        try { await ReadAsync(); }
        catch (Exception ex) { Logger.LogError(ex, "Cannot read tweaks"); }
        finally { SetBusy(false); }
    }

    private async Task ReadAsync(string? group = null)
    {
        var rows = _all.Where(g => group == null || g.Name == group).SelectMany(g => g.Rows).ToList();
        var states = await _engine.ReadAsync(rows.Select(r => r.Tweak));
        foreach (var row in rows)
        {
            var state = states[row.Tweak.Id];
            row.IsAvailable = state != TweakState.Unavailable;
            row.Note = _engine.UnavailableReason(row.Tweak) ?? (row.IsAvailable ? row.Tweak.Note : "No está disponible en este equipo.");
            row.Show(state == TweakState.On);
        }
    }

    [RelayCommand]
    private async Task ToggleAsync(TweakRow? row)
    {
        if (row == null) return;
        var want = !row.IsOn; // the switch already flipped visually; IsOn still holds the old value
        if (IsBusy || !await ChangeSafety.EnsureAdminAsync(_admin, _dialog) ||
            (want && row.Tweak.Warning != null && !await _dialog.ShowConfirmationAsync(row.Title, $"{row.Description}\n\n{row.Tweak.Warning}", "Continuar", "Cancelar")))
        {
            row.Show(row.IsOn);
            return;
        }

        SetBusy(true, $"{(want ? "Aplicando" : "Revirtiendo")}: {row.Title}...");
        try
        {
            var (ok, message) = await _engine.SetAsync(row.Tweak, want);
            await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, row.Title, "Tweak", want ? "Activado" : "Revertido", ok, message);
            if (row.Tweak.Group is SystemTweaks.Dns or SystemTweaks.Network) await ReadAsync(row.Tweak.Group); // turning one on can turn others off
            else row.Show(ok ? want : row.IsOn);
            if (!ok) await _dialog.ShowErrorAsync("No se pudo aplicar", message);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Tweak failed: {Tweak}", row.Title);
            row.Show(row.IsOn);
            await _dialog.ShowErrorAsync("No se pudo aplicar", ex.Message);
        }
        finally { SetBusy(false); }
    }

    [RelayCommand]
    private async Task FastestDnsAsync()
    {
        if (IsBusy || !await ChangeSafety.EnsureAdminAsync(_admin, _dialog)) return;
        SetBusy(true, "Midiendo los servidores DNS...");
        try
        {
            var times = await DnsSpeed.MeasureAsync(SystemTweaks.NeutralDns);
            if (times.Count == 0)
            {
                await _dialog.ShowWarningAsync("DNS más rápido", "Ningún servidor respondió. Revisa tu conexión a Internet.");
                return;
            }
            var best = SystemTweaks.Get(times[0].Id);
            var list = string.Join("\n", times.Select(t => $"{SystemTweaks.Get(t.Id).Title}: {t.Milliseconds} ms"));
            if (!await _dialog.ShowConfirmationAsync("DNS más rápido", $"{list}\n\n¿Usar {best.Title}?", "Usar", "Cancelar")) return;

            if ((await _engine.ReadAsync(new[] { best }))[best.Id] == TweakState.On) return; // already in use: applying it again would forget the DNS from before
            var (ok, message) = await _engine.SetAsync(best, true);
            await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, best.Title, "Tweak", "Activado", ok, message);
            await ReadAsync(SystemTweaks.Dns);
            if (!ok) await _dialog.ShowErrorAsync("No se pudo aplicar", message);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Fastest DNS failed");
            await _dialog.ShowErrorAsync("No se pudo aplicar", ex.Message);
        }
        finally { SetBusy(false); }
    }

    private const string FileFilter = "Ajustes de LagOS (*.json)|*.json";

    [RelayCommand]
    private async Task ExportAsync()
    {
        var file = new SaveFileDialog { Title = Lang.T("Exportar ajustes"), Filter = Lang.T(FileFilter), FileName = "LagOS-ajustes.json" };
        if (!IsBusy && file.ShowDialog() == true) await ExportToAsync(file.FileName);
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        var file = new OpenFileDialog { Title = Lang.T("Importar ajustes"), Filter = Lang.T(FileFilter) };
        if (!IsBusy && await ChangeSafety.EnsureAdminAsync(_admin, _dialog) && file.ShowDialog() == true) await ImportFromAsync(file.FileName);
    }

    public async Task ExportToAsync(string path)
    {
        SetBusy(true, "Exportando...");
        try
        {
            await ReadAsync(); // what Windows has now, not what the page showed when it was opened
            var on = _all.SelectMany(g => g.Rows).Where(r => r.IsOn).Select(r => r.Tweak.Id).ToList();
            await File.WriteAllTextAsync(path, TweakFile.Write(on));
            await _dialog.ShowInfoAsync("Ajustes exportados", $"{on.Count} ajustes activos guardados en:\n{path}");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Export failed");
            await _dialog.ShowErrorAsync("No se pudo exportar", ex.Message);
        }
        finally { SetBusy(false); }
    }

    /// <summary>Turns on what the file lists. It never turns anything off.</summary>
    public async Task ImportFromAsync(string path)
    {
        IReadOnlyList<SystemTweak> tweaks;
        int unknown;
        try
        {
            (tweaks, unknown) = TweakFile.Read(await File.ReadAllTextAsync(path));
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Import failed");
            await _dialog.ShowErrorAsync("No se pudo importar", ex.Message);
            return;
        }
        await ActivateAsync("Importar ajustes", tweaks, unknown);
    }

    [RelayCommand]
    private async Task PresetAsync(string name)
    {
        if (!IsBusy && await ChangeSafety.EnsureAdminAsync(_admin, _dialog))
            await ActivateAsync($"Preajuste {name}", SystemTweaks.Presets[name].Select(SystemTweaks.Get).ToList(), 0);
    }

    private async Task ActivateAsync(string title, IReadOnlyList<SystemTweak> tweaks, int unknown)
    {
        SetBusy(true, "Leyendo cómo está cada ajuste...");
        try
        {
            await ReadAsync();
            var rows = _all.SelectMany(g => g.Rows).Where(r => tweaks.Contains(r.Tweak)).ToList();
            var pending = rows.Where(r => r.IsAvailable && !r.IsOn).ToList();
            var skipped = unknown + rows.Count(r => !r.IsAvailable);
            var note = skipped > 0 ? $"\n\nNo disponibles en este equipo: {skipped}." : "";
            if (pending.Count == 0)
            {
                await _dialog.ShowInfoAsync(title, $"No hay nada que cambiar.{note}");
                return;
            }

            // The risky ones are always named, whatever the length of the list.
            var risky = pending.Where(r => r.Tweak.Warning != null).Select(r => $"⚠ {r.Title}: {r.Tweak.Warning}");
            var safe = pending.Where(r => r.Tweak.Warning == null).Select(r => r.Title).ToList();
            var names = string.Join(", ", safe.Take(15)) + (safe.Count > 15 ? $" y {safe.Count - 15} más" : "");
            if (!await _dialog.ShowConfirmationAsync($"¿Activar {pending.Count} ajustes?", $"{string.Join("\n\n", risky.Append(names).Where(t => t.Length > 0))}{note}", "Activar", "Cancelar")) return;

            SetBusy(true, "Creando un punto de restauración...");
            if (!await ChangeSafety.EnsureRestorePointAsync(_restorePoints, _dialog)) return;

            var failed = new List<string>();
            foreach (var row in pending)
            {
                SetBusy(true, $"Aplicando: {row.Title}...");
                var (ok, message) = await _engine.SetAsync(row.Tweak, true);
                await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, row.Title, "Tweak", "Activado", ok, message);
                if (!ok) failed.Add($"{row.Title}: {message}");
            }
            await ReadAsync();
            var result = $"Ajustes activados: {pending.Count - failed.Count} de {pending.Count}. Reinicia el equipo para que todos hagan efecto.";
            if (failed.Count == 0) await _dialog.ShowInfoAsync(title, result);
            else await _dialog.ShowWarningAsync(title, $"{result}\n\n{string.Join("\n", failed)}");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Activate failed");
            await _dialog.ShowErrorAsync("No se pudo aplicar", ex.Message);
        }
        finally { SetBusy(false); }
    }
}
