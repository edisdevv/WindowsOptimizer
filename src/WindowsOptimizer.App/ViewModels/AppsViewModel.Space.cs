namespace WindowsOptimizer.App.ViewModels;

using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.App.Services;

public sealed partial class CleanupRow : ObservableObject
{
    public CleanupRow(CleanCategory category, long size) { Category = category; SizeText = AppSize.Format(size); _isSelected = category.Default && size > 0; }

    public CleanCategory Category { get; }
    public string SizeText { get; }
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Clean-up with a preview, and where the disk space goes.</summary>
public partial class AppsViewModel
{
    private readonly Stack<DiskNode> _parents = new();

    [ObservableProperty] private IReadOnlyList<CleanupRow> _cleanupRows = Array.Empty<CleanupRow>();
    [ObservableProperty] private DiskNode? _folder;

    [RelayCommand]
    private async Task PreviewCleanupAsync()
    {
        SetBusy(true, "Calculando cuánto ocupa cada cosa...");
        try { CleanupRows = await Task.Run(() => CacheCleaner.Categories.Select(c => new CleanupRow(c, CacheCleaner.Size(c))).ToList()); }
        catch (Exception ex) { Logger.LogError(ex, "Cleanup preview failed"); await _dialog.ShowErrorAsync("Error", ex.Message); }
        finally { SetBusy(false); }
    }

    [RelayCommand]
    private async Task CleanSelectedAsync()
    {
        var chosen = CleanupRows.Where(r => r.IsSelected).Select(r => r.Category).ToList();
        if (chosen.Count == 0)
        {
            await _dialog.ShowInfoAsync("Nada seleccionado", "Marca primero lo que quieres borrar.");
            return;
        }
        if (!await _dialog.ShowConfirmationAsync("Borrar lo marcado",
                $"Se borrará:\n\n{string.Join("\n", chosen.Select(c => $"• {c.Name}"))}\n\nLos archivos en uso se conservan.", "Borrar", "Cancelar")) return;

        long freed = 0;
        SetBusy(true, "Borrando caché...");
        try
        {
            freed = await CacheCleaner.CleanAsync(chosen);
            _sessionFreed += freed;
            FreedText = AppSize.Format(_sessionFreed);
            FreedCaption = $"Última: caché — {AppSize.Format(freed)}";
        }
        catch (Exception ex) { Logger.LogError(ex, "Cleanup failed"); await _dialog.ShowErrorAsync("Error", ex.Message); }
        finally { SetBusy(false); }
        await PreviewCleanupAsync();
    }

    [RelayCommand]
    private async Task AnalyzeDiskAsync()
    {
        SetBusy(true, "Analizando el disco. Puede tardar varios minutos...");
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory)!;
            var scan = await Task.Run(() => DiskUsage.Scan(root));
            _parents.Clear();
            Folder = scan;
        }
        catch (Exception ex) { Logger.LogError(ex, "Disk analysis failed"); await _dialog.ShowErrorAsync("Error", ex.Message); }
        finally { SetBusy(false); }
    }

    [RelayCommand]
    private void OpenFolder(DiskNode? node)
    {
        if (node is not { IsFolder: true } || Folder == null) return;
        _parents.Push(Folder);
        Folder = node;
    }

    [RelayCommand]
    private void FolderUp()
    {
        if (_parents.TryPop(out var parent)) Folder = parent;
    }

    [RelayCommand]
    private async Task ShowInExplorerAsync(DiskNode? node)
    {
        if (node == null) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{node.Path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { await _dialog.ShowErrorAsync("No se pudo abrir", ex.Message); }
    }
}
