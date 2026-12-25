namespace WindowsOptimizer.App.Services;

using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

/// <summary>Applies the Gaming profile while one of the chosen games runs and puts it back when it closes.</summary>
// shortcut: it only watches while LagOS is open. Whatever is left applied is reverted the next time it opens.
public sealed class GameMode
{
    /// <summary>Saved after every step, so a crash or a power cut still knows what to revert.</summary>
    private sealed class State
    {
        public bool Enabled { get; set; }
        public bool Active { get; set; }
        public List<string> Games { get; set; } = new();
        public List<string> Tweaks { get; set; } = new();
        public List<string> Services { get; set; } = new();
    }

    private readonly TweakEngine _engine;
    private readonly IServiceManager _services;
    private readonly IAdminRightsChecker _admin;
    private readonly ILogger<GameMode> _logger;
    private readonly string _file;
    private readonly Func<IEnumerable<string>> _running;
    private readonly OptimizationProfile _profile;
    private readonly State _state;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DispatcherTimer? _timer;

    public GameMode(TweakEngine engine, IServiceManager services, IAdminRightsChecker admin, ILogger<GameMode> logger)
        : this(engine, services, admin, logger,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsOptimizer", "game-mode.json"),
            RunningProcesses, OptimizationProfiles.Gaming) { }

    public GameMode(TweakEngine engine, IServiceManager services, IAdminRightsChecker admin, ILogger<GameMode> logger,
        string file, Func<IEnumerable<string>> running, OptimizationProfile profile)
    {
        (_engine, _services, _admin, _logger, _file, _running, _profile) = (engine, services, admin, logger, file, running, profile);
        State? saved = null;
        try { if (File.Exists(file)) saved = JsonSerializer.Deserialize<State>(File.ReadAllText(file)); }
        catch (Exception ex) { logger.LogWarning(ex, "Cannot read game mode settings"); }
        _state = saved ?? new State();
    }

    public bool Enabled => _state.Enabled;
    public bool Active => _state.Active;
    public IReadOnlyList<string> Games => _state.Games.ToList();
    public event Action? Changed;

    public void SetEnabled(bool enabled) { _state.Enabled = enabled; Save(); }

    public void AddGame(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (_state.Games.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        _state.Games.Add(name);
        Save();
    }

    public void RemoveGame(string name) { _state.Games.Remove(name); Save(); }

    /// <summary>Checks every few seconds for as long as the app is open.</summary>
    public void Watch()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();
    }

    public async Task TickAsync()
    {
        if (!_admin.IsRunningAsAdmin()) return; // nothing could be switched, so nothing is forgotten either
        if (!await _gate.WaitAsync(0)) return; // still switching from the last tick
        try
        {
            var playing = _state.Enabled && _state.Games.Count > 0 &&
                          _running().Intersect(_state.Games, StringComparer.OrdinalIgnoreCase).Any();
            if (playing != _state.Active) await SwitchAsync(playing);
        }
        catch (Exception ex) { _logger.LogError(ex, "Game mode failed"); }
        finally { _gate.Release(); }
    }

    /// <summary>Puts everything back now, waiting for a switch in progress.</summary>
    public async Task RevertAsync()
    {
        await _gate.WaitAsync();
        try { if (_state.Active) await SwitchAsync(false); }
        catch (Exception ex) { _logger.LogError(ex, "Game mode revert failed"); }
        finally { _gate.Release(); }
    }

    private async Task SwitchAsync(bool on)
    {
        Interlocked.Increment(ref ViewModelBase.Operations); // a restart waits for it
        try
        {
            if (on) await ApplyAsync(); else await RestoreAsync();
        }
        finally { Interlocked.Decrement(ref ViewModelBase.Operations); }
        Changed?.Invoke();
        Toast.Show("Modo juego", on ? "Perfil Gaming aplicado." : "Perfil Gaming revertido.");
    }

    private async Task ApplyAsync()
    {
        _state.Active = true;
        Save();

        var states = await _engine.ReadAsync(_profile.Steps);
        foreach (var step in _profile.Steps.Where(s => states[s.Id] == TweakState.Off))
        {
            var added = !_state.Tweaks.Contains(step.Id);
            if (added) _state.Tweaks.Add(step.Id);
            Save();
            var (ok, message) = await _engine.SetAsync(step, true);
            if (ok) continue;
            _logger.LogWarning("Game mode could not apply {Tweak}: {Message}", step.Id, message);
            if (added) _state.Tweaks.Remove(step.Id);
            Save();
        }

        // Stopped, never disabled: a restart brings them back even if LagOS never gets to revert
        var running = (await _services.GetAllServicesAsync()).Where(s => s.CurrentStatus == ServiceStatus.Running && !s.IsCritical &&
            _profile.Services.Contains(s.Name, StringComparer.OrdinalIgnoreCase));
        foreach (var service in running.ToList())
        {
            if (!(await Task.Run(() => _services.StopServiceAsync(service.Name))).Success) continue;
            if (!_state.Services.Contains(service.Name)) _state.Services.Add(service.Name);
            Save();
        }
    }

    /// <summary>What cannot be put back stays on the list for the next time.</summary>
    private async Task RestoreAsync()
    {
        foreach (var id in _state.Tweaks.ToList())
        {
            var (ok, message) = await _engine.RestoreAsync(_profile.Steps.FirstOrDefault(s => s.Id == id) ?? SystemTweaks.Get(id));
            if (ok) _state.Tweaks.Remove(id);
            else _logger.LogWarning("Game mode could not revert {Tweak}: {Message}", id, message);
            Save();
        }
        foreach (var name in _state.Services.ToList())
        {
            if ((await Task.Run(() => _services.StartServiceAsync(name))).Success) _state.Services.Remove(name);
            Save();
        }
        _state.Active = false;
        Save();
    }

    private static IEnumerable<string> RunningProcesses() => Process.GetProcesses().Select(p => { using (p) return p.ProcessName; }).ToList();

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file, JsonSerializer.Serialize(_state));
    }
}
