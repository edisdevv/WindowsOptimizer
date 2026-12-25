namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Windows.Threading;
using WindowsOptimizer.App.Controls;
using WindowsOptimizer.App.Services;

public partial class InfoViewModel : ViewModelBase
{
    private readonly SystemMonitor _monitor = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly List<double> _cpuHist = new(), _gpuHist = new(), _ramHist = new();
    private bool _reading, _namesLoaded;

    [ObservableProperty] private double _cpuPercent;
    [ObservableProperty] private string _cpuLabel = "…";
    [ObservableProperty] private string _cpuName = "Procesador";
    [ObservableProperty] private string _cpuDetail = "";
    [ObservableProperty] private IReadOnlyList<double> _cpuHistory = Array.Empty<double>();

    [ObservableProperty] private double _gpuPercent;
    [ObservableProperty] private string _gpuLabel = "…";
    [ObservableProperty] private string _gpuName = "Tarjeta gráfica";
    [ObservableProperty] private string _gpuDetail = "";
    [ObservableProperty] private IReadOnlyList<double> _gpuHistory = Array.Empty<double>();

    [ObservableProperty] private double _ramPercent;
    [ObservableProperty] private string _ramLabel = "…";
    [ObservableProperty] private string _ramName = "Memoria RAM";
    [ObservableProperty] private string _ramDetail = "";
    [ObservableProperty] private IReadOnlyList<double> _ramHistory = Array.Empty<double>();

    [ObservableProperty] private double _diskPercent;
    [ObservableProperty] private string _diskLabel = "…";
    [ObservableProperty] private string _diskName = "Almacenamiento";
    [ObservableProperty] private string _diskDetail = "";
    [ObservableProperty] private string _otherDrives = "";

    private bool _visible, _disksLoaded;

    [ObservableProperty] private IReadOnlyList<DiskReport> _disks = Array.Empty<DiskReport>();
    [ObservableProperty] private string _disksText = "Leyendo los discos...";

    [RelayCommand]
    private Task RefreshDisksAsync()
    {
        Disks = Array.Empty<DiskReport>();
        DisksText = "Leyendo los discos...";
        return ReadDisksAsync();
    }

    private async Task ReadDisksAsync()
    {
        try
        {
            Disks = await DiskHealth.ReadAsync();
            DisksText = Disks.Count == 0 ? "No disponible" : "";
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read disk health");
            DisksText = "Windows no dio datos de los discos.";
        }
    }

    public InfoViewModel(ILogger<InfoViewModel> logger) : base(logger)
    {
        _timer.Tick += async (_, _) => await ReadAsync();
    }

    /// <summary>Reading the disks is slow, so only the first visit does it.</summary>
    public void LoadDisks()
    {
        if (!_disksLoaded) { _disksLoaded = true; _ = ReadDisksAsync(); }
    }

    /// <summary>Called when the page becomes visible.</summary>
    public async void Start()
    {
        _visible = true;
        if (!_namesLoaded)
        {
            _namesLoaded = true;
            var names = await Task.Run(() => _monitor.ReadNames());
            CpuName = names.Cpu; CpuDetail = names.CpuDetail;
            GpuName = names.Gpu;
            RamName = names.Ram;
            DiskName = names.Disk;
        }
        await ReadAsync();
        if (_visible) _timer.Start(); // Stop() may have run while we were awaiting
    }

    /// <summary>Called when the page is hidden, so nothing is polled in the background.</summary>
    public void Stop() { _visible = false; _timer.Stop(); }

    private async Task ReadAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            var (cpu, gpu, ram, drives) = await Task.Run(() => (_monitor.ReadCpu(), _monitor.ReadGpu(), _monitor.ReadRam(), _monitor.ReadDrives()));

            if (cpu is double c)
            {
                CpuPercent = c; CpuLabel = $"{c:0}%";
                CpuHistory = Push(_cpuHist, c);
            }

            if (gpu is double g)
            {
                GpuPercent = g; GpuLabel = $"{g:0}%";
                GpuHistory = Push(_gpuHist, g);
                GpuDetail = "Carga del motor gráfico más activo";
            }
            else
            {
                GpuPercent = 0; GpuLabel = "N/D";
                GpuDetail = "Windows no expone la carga de esta GPU";
            }

            RamPercent = ram.Percent; RamLabel = $"{ram.Percent:0}%";
            RamDetail = $"{ServiceMemory.Format(ram.Used)} usados de {ServiceMemory.Format(ram.Total)}";
            RamHistory = Push(_ramHist, ram.Percent);

            var system = Environment.GetFolderPath(Environment.SpecialFolder.System)[..2];
            var main = drives.FirstOrDefault(d => d.Letter.Equals(system, StringComparison.OrdinalIgnoreCase)) ?? drives.FirstOrDefault();
            if (main != null)
            {
                DiskPercent = main.Percent; DiskLabel = $"{main.Percent:0}%";
                DiskDetail = $"Unidad {main.Letter} · {ServiceMemory.Format(main.Total - main.Used)} libres de {ServiceMemory.Format(main.Total)}";
            }
            OtherDrives = string.Join("\n", drives.Where(d => d != main)
                .Select(d => $"{d.Letter}  {ServiceMemory.Format(d.Total - d.Used)} libres de {ServiceMemory.Format(d.Total)}"));
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read system load");
        }
        finally
        {
            _reading = false;
        }
    }

    private static IReadOnlyList<double> Push(List<double> history, double value)
    {
        history.Add(value);
        if (history.Count > Sparkline.Capacity) history.RemoveAt(0);
        return history.ToList();
    }
}
