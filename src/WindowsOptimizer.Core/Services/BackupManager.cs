namespace WindowsOptimizer.Core.Services;

using System.Text.Json;
using System.Text.Json.Nodes;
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

    public async Task<BackupEntry> CreateServicesBackupAsync(string description, IReadOnlyCollection<string>? serviceNames = null, CancellationToken ct = default)
    {
        var services = await _serviceManager.GetAllServicesAsync(ct);
        // Reading state needs no elevation, so do not filter on CanBeModified
        var names = services.Where(s => !s.IsCritical && (serviceNames == null || serviceNames.Contains(s.Name)))
            .Select(s => s.Name).ToList();
        var originalStates = await _serviceManager.BackupServicesAsync(names, ct);

        var backupId = Guid.NewGuid().ToString("N")[..12];
        var fileName = $"services_{backupId}.json";
        var filePath = Path.Combine(_backupDirectory, fileName);

        var backupData = new ServicesBackupData
        {
            Id = backupId,
            Type = BackupType.Services,
            CreatedAt = DateTime.UtcNow,
            Description = description,
            ServiceStates = originalStates.ToList(),
            ItemsCount = originalStates.Count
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
            }).ToList(),
            ItemsCount = settings.Count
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
        var servicesBackup = await CreateServicesBackupAsync($"Completa: {description}", null, ct);
        var privacyBackup = await CreatePrivacyBackupAsync($"Completa: {description}", ct);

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
            PrivacyBackupId = privacyBackup.Id,
            ItemsCount = servicesBackup.ItemsCount + privacyBackup.ItemsCount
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

            if (restored + failed == 0)
            {
                return new RestoreOperationResult(false, backupId, 0, 0, "La copia no contiene datos que restaurar");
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

        var content = await File.ReadAllTextAsync(backup.FilePath, ct);
        string? servicesContent = null, privacyContent = null;
        if (backup.Type == BackupType.Full)
        {
            var full = JsonSerializer.Deserialize<FullBackupData>(content, JsonOptions)!;
            servicesContent = await File.ReadAllTextAsync(PathFor(BackupType.Services, full.ServicesBackupId), ct);
            privacyContent = await File.ReadAllTextAsync(PathFor(BackupType.Privacy, full.PrivacyBackupId), ct);
        }

        var exportData = new ExportBackupData
        {
            Backup = backup,
            ExportedAt = DateTime.UtcNow,
            MachineName = Environment.MachineName,
            Content = content,
            ServicesContent = servicesContent,
            PrivacyContent = privacyContent
        };

        var json = JsonSerializer.Serialize(exportData, JsonOptions);
        await File.WriteAllTextAsync(filePath, json, ct);
        
        _logger.LogInformation("Exported backup {BackupId} to {FilePath}", backupId, filePath);
        return filePath;
    }

    public async Task<BackupEntry> ImportBackupAsync(string filePath, CancellationToken ct = default)
    {
        var json = await File.ReadAllTextAsync(filePath, ct);
        ExportBackupData? exportData;
        try { exportData = JsonSerializer.Deserialize<ExportBackupData>(json, JsonOptions); }
        catch (JsonException) { exportData = null; }
        
        if (exportData?.Backup == null || string.IsNullOrEmpty(exportData.Content))
            throw new InvalidDataException("El archivo no es una copia de seguridad de LagOS.");

        // Ids are always regenerated, so an import never overwrites an existing backup
        var type = exportData.Backup.Type;
        var newId = NewId();
        var content = WithId(exportData.Content, newId);

        if (type == BackupType.Full)
        {
            if (string.IsNullOrEmpty(exportData.ServicesContent) || string.IsNullOrEmpty(exportData.PrivacyContent))
                throw new InvalidDataException("La copia completa está incompleta");

            var servicesId = NewId();
            var privacyId = NewId();
            await File.WriteAllTextAsync(PathFor(BackupType.Services, servicesId), WithId(exportData.ServicesContent, servicesId).ToJsonString(JsonOptions), ct);
            await File.WriteAllTextAsync(PathFor(BackupType.Privacy, privacyId), WithId(exportData.PrivacyContent, privacyId).ToJsonString(JsonOptions), ct);

            content["servicesBackupId"] = servicesId;
            content["privacyBackupId"] = privacyId;
        }

        await File.WriteAllTextAsync(PathFor(type, newId), content.ToJsonString(JsonOptions), ct);

        _logger.LogInformation("Imported backup as {NewId} from {FilePath}", newId, filePath);
        return await GetBackupAsync(newId, ct) ?? throw new InvalidDataException("No se pudo leer la copia importada");
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];

    private static JsonObject WithId(string json, string id)
    {
        var node = JsonNode.Parse(json)!.AsObject();
        node["id"] = id;
        return node;
    }

    private string PathFor(BackupType type, string id)
        => Path.Combine(_backupDirectory, $"{type.ToString().ToLowerInvariant()}_{id}.json");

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

        if (!File.Exists(filePath)) return (0, 1); // a missing part is a failure, not an empty one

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

        if (!File.Exists(filePath)) return (0, 1); // a missing part is a failure, not an empty one

        var data = JsonSerializer.Deserialize<PrivacyBackupData>(await File.ReadAllTextAsync(filePath, ct), JsonOptions);
        if (data == null) return (0, 0);

        var current = (await _privacyManager.GetAllPrivacySettingsAsync(ct)).ToDictionary(s => s.Id, s => s.CurrentValue);

        int restored = 0, failed = 0;
        foreach (var setting in data.Settings)
        {
            ct.ThrowIfCancellationRequested();
            if (current.TryGetValue(setting.Id, out var value) && value == setting.CurrentValue)
            {
                restored++;
                continue;
            }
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
    public string MachineName { get; init; } = "";
    public string Content { get; init; } = "";
    public string? ServicesContent { get; init; }
    public string? PrivacyContent { get; init; }
}