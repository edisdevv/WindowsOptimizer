namespace WindowsOptimizer.Core.Services;

using System.Text.Json;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class BackupManager : IBackupManager
{
    private readonly ILogger<BackupManager> _logger;
    private readonly IServiceManager _serviceManager;
    private readonly IPrivacyManager _privacyManager;
    private readonly string _backupDirectory;

    public BackupManager(ILogger<BackupManager> logger, IServiceManager serviceManager, IPrivacyManager privacyManager)
    {
        _logger = logger;
        _serviceManager = serviceManager;
        _privacyManager = privacyManager;
        _backupDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WindowsOptimizer", "Backups");
        
        Directory.CreateDirectory(_backupDirectory);
    }

    public async Task<BackupEntry> CreateServicesBackupAsync(string description, CancellationToken ct = default)
    {
        var services = await _serviceManager.GetAllServicesAsync(ct);
        var serviceNames = services.Where(s => s.CanBeModified && !s.IsCritical).Select(s => s.Name).ToList();
        var originalStates = await _serviceManager.BackupServicesAsync(serviceNames, ct);

        var backupId = Guid.NewGuid().ToString("N")[..12];
        var fileName = $"services_{backupId}.json";
        var filePath = Path.Combine(_backupDirectory, fileName);

        var backupData = new ServicesBackupData
        {
            Id = backupId,
            Type = BackupType.Services,
            CreatedAt = DateTime.UtcNow,
            Description = description,
            ServiceStates = originalStates.ToList()
        };

        var json = JsonSerializer.Serialize(backupData, JsonOptions);
        await File.WriteAllTextAsync(filePath, json, ct);

        var entry = new BackupEntry(
            Id: backupId,
            Type: BackupType.Services,
            CreatedAt: backupData.CreatedAt,
            Description: description,
            FilePath: filePath,
            SizeBytes: new FileInfo(filePath).Length,
            ItemsCount: originalStates.Count,
            WindowsVersionAtBackup: (await GetSystemInfoAsync()).Version,
            BuildNumberAtBackup: (await GetSystemInfoAsync()).BuildNumber
        );

        _logger.LogInformation("Created services backup {BackupId} with {Count} services", backupId, originalStates.Count);
        return entry;
    }

    public async Task<BackupEntry> CreatePrivacyBackupAsync(string description, CancellationToken ct = default)
    {
        var settings = await _privacyManager.GetAllPrivacySettingsAsync(ct);
        
        var backupId = Guid.NewGuid().ToString("N")[..12];
        var fileName = $"privacy_{backupId}.json";
        var filePath = Path.Combine(_backupDirectory, fileName);

        var backupData = new PrivacyBackupData
        {
            Id = backupId,
            Type = BackupType.Privacy,
            CreatedAt = DateTime.UtcNow,
            Description = description,
            Settings = settings.Select(s => new PrivacySettingBackup
            {
                Id = s.Id,
                CurrentValue = s.CurrentValue
            }).ToList()
        };

        var json = JsonSerializer.Serialize(backupData, JsonOptions);
        await File.WriteAllTextAsync(filePath, json, ct);

        var entry = new BackupEntry(
            Id: backupId,
            Type: BackupType.Privacy,
            CreatedAt: backupData.CreatedAt,
            Description: description,
            FilePath: filePath,
            SizeBytes: new FileInfo(filePath).Length,
            ItemsCount: backupData.Settings.Count,
            WindowsVersionAtBackup: (await GetSystemInfoAsync()).Version,
            BuildNumberAtBackup: (await GetSystemInfoAsync()).BuildNumber
        );

        _logger.LogInformation("Created privacy backup {BackupId} with {Count} settings", backupId, backupData.Settings.Count);
        return entry;
    }

    public async Task<BackupEntry> CreateFullBackupAsync(string description, CancellationToken ct = default)
    {
        var servicesBackup = await CreateServicesBackupAsync($"Full: {description}", ct);
        var privacyBackup = await CreatePrivacyBackupAsync($"Full: {description}", ct);

        var backupId = Guid.NewGuid().ToString("N")[..12];
        var fileName = $"full_{backupId}.json";
        var filePath = Path.Combine(_backupDirectory, fileName);

        var backupData = new FullBackupData
        {
            Id = backupId,
            Type = BackupType.Full,
            CreatedAt = DateTime.UtcNow,
            Description = description,
            ServicesBackupId = servicesBackup.Id,
            PrivacyBackupId = privacyBackup.Id
        };

        var json = JsonSerializer.Serialize(backupData, JsonOptions);
        await File.WriteAllTextAsync(filePath, json, ct);

        var entry = new BackupEntry(
            Id: backupId,
            Type: BackupType.Full,
            CreatedAt: backupData.CreatedAt,
            Description: description,
            FilePath: filePath,
            SizeBytes: new FileInfo(filePath).Length,
            ItemsCount: servicesBackup.ItemsCount + privacyBackup.ItemsCount,
            WindowsVersionAtBackup: (await GetSystemInfoAsync()).Version,
            BuildNumberAtBackup: (await GetSystemInfoAsync()).BuildNumber
        );

        _logger.LogInformation("Created full backup {BackupId}", backupId);
        return entry;
    }

    public async Task<IReadOnlyList<BackupEntry>> ListBackupsAsync(CancellationToken ct = default)
    {
        var entries = new List<BackupEntry>();
        
        foreach (var file in Directory.GetFiles(_backupDirectory, "*.json"))
        {
            ct.ThrowIfCancellationRequested();
            
            try
            {
                var json = await File.ReadAllTextAsync(file, ct);
                var baseBackup = JsonSerializer.Deserialize<BackupDataBase>(json, JsonOptions);
                if (baseBackup != null)
                {
                    entries.Add(new BackupEntry(
                        Id: baseBackup.Id,
                        Type: baseBackup.Type,
                        CreatedAt: baseBackup.CreatedAt,
                        Description: baseBackup.Description,
                        FilePath: file,
                        SizeBytes: new FileInfo(file).Length,
                        ItemsCount: baseBackup.ItemsCount,
                        WindowsVersionAtBackup: baseBackup.WindowsVersionAtBackup,
                        BuildNumberAtBackup: baseBackup.BuildNumberAtBackup
                    ));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error reading backup file {File}", file);
            }
        }

        return entries.OrderByDescending(e => e.CreatedAt).ToList();
    }

    public async Task<RestoreOperationResult> RestoreBackupAsync(string backupId, CancellationToken ct = default)
    {
        var backup = await GetBackupAsync(backupId, ct);
        if (backup == null)
        {
            return new RestoreOperationResult(false, backupId, 0, 0, "Backup no encontrado");
        }

        int restored = 0, failed = 0;
        
        try
        {
            if (backup.Type == BackupType.Services || backup.Type == BackupType.Full)
            {
                var (r, f) = await RestoreServicesAsync(backupId, ct);
                restored += r;
                failed += f;
            }

            if (backup.Type == BackupType.Privacy || backup.Type == BackupType.Full)
            {
                var (r, f) = await RestorePrivacyAsync(backupId, ct);
                restored += r;
                failed += f;
            }

            return new RestoreOperationResult(
                failed == 0, backupId, restored, failed,
                failed == 0 ? "Restauración completada" : $"Restauración parcial: {restored} OK, {failed} fallidos");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restoring backup {BackupId}", backupId);
            return new RestoreOperationResult(false, backupId, restored, failed, $"Error: {ex.Message}", ex);
        }
    }

    public async Task<bool> DeleteBackupAsync(string backupId, CancellationToken ct = default)
    {
        var backup = await GetBackupAsync(backupId, ct);
        if (backup == null) return false;

        try
        {
            if (backup.Type == BackupType.Full)
            {
                var data = JsonSerializer.Deserialize<FullBackupData>(await File.ReadAllTextAsync(backup.FilePath, ct), JsonOptions);
                if (data != null)
                {
                    var svcFile = Path.Combine(_backupDirectory, $"services_{data.ServicesBackupId}.json");
                    var prvFile = Path.Combine(_backupDirectory, $"privacy_{data.PrivacyBackupId}.json");
                    if (File.Exists(svcFile)) File.Delete(svcFile);
                    if (File.Exists(prvFile)) File.Delete(prvFile);
                }
            }

            File.Delete(backup.FilePath);
            _logger.LogInformation("Deleted backup {BackupId}", backupId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting backup {BackupId}", backupId);
            return false;
        }
    }

    public async Task<BackupEntry?> GetBackupAsync(string backupId, CancellationToken ct = default)
    {
        var backups = await ListBackupsAsync(ct);
        return backups.FirstOrDefault(b => b.Id.Equals(backupId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<string> ExportBackupAsync(string backupId, string filePath, CancellationToken ct = default)
    {
        var backup = await GetBackupAsync(backupId, ct);
        if (backup == null) throw new FileNotFoundException("Backup no encontrado");

        var exportData = new ExportBackupData
        {
            Backup = backup,
            ExportedAt = DateTime.UtcNow,
            ExportedBy = Environment.UserName,
            MachineName = Environment.MachineName
        };

        var json = JsonSerializer.Serialize(exportData, JsonOptions);
        await File.WriteAllTextAsync(filePath, json, ct);
        
        _logger.LogInformation("Exported backup {BackupId} to {FilePath}", backupId, filePath);
        return filePath;
    }

    public async Task<BackupEntry> ImportBackupAsync(string filePath, CancellationToken ct = default)
    {
        var json = await File.ReadAllTextAsync(filePath, ct);
        var exportData = JsonSerializer.Deserialize<ExportBackupData>(json, JsonOptions);
        
        if (exportData?.Backup == null)
            throw new InvalidDataException("Archivo de backup inválido");

        var newId = Guid.NewGuid().ToString("N")[..12];
        var newFileName = $"{exportData.Backup.Type}_{newId}.json";
        var newFilePath = Path.Combine(_backupDirectory, newFileName);

        var newBackup = exportData.Backup with { Id = newId, FilePath = newFilePath };
        
        var backupJson = JsonSerializer.Serialize(newBackup, JsonOptions);
        await File.WriteAllTextAsync(newFilePath, backupJson, ct);

        _logger.LogInformation("Imported backup as {NewId} from {FilePath}", newId, filePath);
        return newBackup;
    }

    private async Task<(int restored, int failed)> RestoreServicesAsync(string backupId, CancellationToken ct)
    {
        var filePath = Path.Combine(_backupDirectory, $"services_{backupId}.json");
        if (!File.Exists(filePath))
        {
            var fullFile = Path.Combine(_backupDirectory, $"full_{backupId}.json");
            if (File.Exists(fullFile))
            {
                var fullData = JsonSerializer.Deserialize<FullBackupData>(await File.ReadAllTextAsync(fullFile, ct), JsonOptions);
                if (fullData != null)
                {
                    filePath = Path.Combine(_backupDirectory, $"services_{fullData.ServicesBackupId}.json");
                }
            }
        }

        if (!File.Exists(filePath)) return (0, 0);

        var data = JsonSerializer.Deserialize<ServicesBackupData>(await File.ReadAllTextAsync(filePath, ct), JsonOptions);
        if (data == null) return (0, 0);

        int restored = 0, failed = 0;
        foreach (var state in data.ServiceStates)
        {
            ct.ThrowIfCancellationRequested();
            var result = await _serviceManager.RestoreServiceAsync(state, ct);
            if (result.Success) restored++; else failed++;
        }

        return (restored, failed);
    }

    private async Task<(int restored, int failed)> RestorePrivacyAsync(string backupId, CancellationToken ct)
    {
        var filePath = Path.Combine(_backupDirectory, $"privacy_{backupId}.json");
        if (!File.Exists(filePath))
        {
            var fullFile = Path.Combine(_backupDirectory, $"full_{backupId}.json");
            if (File.Exists(fullFile))
            {
                var fullData = JsonSerializer.Deserialize<FullBackupData>(await File.ReadAllTextAsync(fullFile, ct), JsonOptions);
                if (fullData != null)
                {
                    filePath = Path.Combine(_backupDirectory, $"privacy_{fullData.PrivacyBackupId}.json");
                }
            }
        }

        if (!File.Exists(filePath)) return (0, 0);

        var data = JsonSerializer.Deserialize<PrivacyBackupData>(await File.ReadAllTextAsync(filePath, ct), JsonOptions);
        if (data == null) return (0, 0);

        int restored = 0, failed = 0;
        foreach (var setting in data.Settings)
        {
            ct.ThrowIfCancellationRequested();
            var result = await _privacyManager.SetPrivacySettingAsync(setting.Id, setting.CurrentValue, ct);
            if (result.Success) restored++; else failed++;
        }

        return (restored, failed);
    }

    private async Task<SystemInfo> GetSystemInfoAsync()
    {
        var provider = new SystemInfoProvider(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SystemInfoProvider>.Instance,
            new AdminRightsChecker());
        return await provider.GetSystemInfoAsync();
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
}

file record BackupDataBase(string Id, BackupType Type, DateTime CreatedAt, string Description, int ItemsCount, WindowsVersion WindowsVersionAtBackup, int BuildNumberAtBackup);
file record ServicesBackupData : BackupDataBase
{
    public List<ServiceOriginalState> ServiceStates { get; init; } = new();
    public ServicesBackupData() : base("", BackupType.Services, DateTime.MinValue, "", 0, WindowsVersion.Unknown, 0) { }
}
file record PrivacyBackupData : BackupDataBase
{
    public List<PrivacySettingBackup> Settings { get; init; } = new();
    public PrivacyBackupData() : base("", BackupType.Privacy, DateTime.MinValue, "", 0, WindowsVersion.Unknown, 0) { }
}
file record PrivacySettingBackup
{
    public string Id { get; init; } = "";
    public bool CurrentValue { get; init; }
}
file record FullBackupData : BackupDataBase
{
    public string ServicesBackupId { get; init; } = "";
    public string PrivacyBackupId { get; init; } = "";
    public FullBackupData() : base("", BackupType.Full, DateTime.MinValue, "", 0, WindowsVersion.Unknown, 0) { }
}
file record ExportBackupData
{
    public BackupEntry Backup { get; init; } = null!;
    public DateTime ExportedAt { get; init; }
    public string ExportedBy { get; init; } = "";
    public string MachineName { get; init; } = "";
}