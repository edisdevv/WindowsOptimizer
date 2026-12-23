namespace WindowsOptimizer.Core.Services;

using System.Text.Json;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class ChangeLogManager : IChangeLogManager
{
    private readonly ILogger<ChangeLogManager> _logger;
    private readonly string _logFilePath;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ChangeLogManager(ILogger<ChangeLogManager> logger)
    {
        _logger = logger;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WindowsOptimizer", "Logs");
        Directory.CreateDirectory(dir);
        _logFilePath = Path.Combine(dir, "changelog.json");
        
        if (!File.Exists(_logFilePath))
        {
            File.WriteAllText(_logFilePath + ".tmp", "[]");
            File.Move(_logFilePath + ".tmp", _logFilePath, true);
        }
    }

    public async Task LogChangeAsync(ChangeLogEntry entry, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var json = await File.ReadAllTextAsync(_logFilePath, ct);
            var entries = JsonSerializer.Deserialize<List<ChangeLogEntry>>(json, JsonOptions) ?? new List<ChangeLogEntry>();
            
            entries.Insert(0, entry);
            
            if (entries.Count > 10000)
            {
                entries = entries.Take(10000).ToList();
            }
            
            var newJson = JsonSerializer.Serialize(entries, JsonOptions);
            await File.WriteAllTextAsync(_logFilePath + ".tmp", newJson, ct);
            File.Move(_logFilePath + ".tmp", _logFilePath, true);
            
            _logger.LogInformation("Logged change: {Type} on {Target}", entry.Type, entry.TargetName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error logging change");
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<IReadOnlyList<ChangeLogEntry>> GetChangeLogAsync(DateTime? since = null, int? limit = null, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var json = await File.ReadAllTextAsync(_logFilePath, ct);
            var entries = JsonSerializer.Deserialize<List<ChangeLogEntry>>(json, JsonOptions) ?? new List<ChangeLogEntry>();
            
            if (since.HasValue)
            {
                entries = entries.Where(e => e.Timestamp >= since.Value).ToList();
            }
            
            if (limit.HasValue)
            {
                entries = entries.Take(limit.Value).ToList();
            }
            
            return entries;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reading change log");
            return Array.Empty<ChangeLogEntry>();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ClearChangeLogAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            await File.WriteAllTextAsync(_logFilePath + ".tmp", "[]", ct);
            File.Move(_logFilePath + ".tmp", _logFilePath, true);
            _logger.LogInformation("Change log cleared");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error clearing change log");
        }
        finally
        {
            _lock.Release();
        }
    }
}