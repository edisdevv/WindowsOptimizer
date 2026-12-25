namespace WindowsOptimizer.App.Services;

using System.Net.Http;
using System.Text.Json;

/// <summary>Asks GitHub for the latest release. Nothing about this PC is sent.</summary>
public static class UpdateCheck
{
    public const string ReleasesPage = "https://github.com/edisdevv/WindowsOptimizer/releases/latest";
    private const string Api = "https://api.github.com/repos/edisdevv/WindowsOptimizer/releases/latest";

    /// <summary>The newer version number, or null when up to date or GitHub cannot be reached.</summary>
    public static async Task<string?> NewerThanAsync(string current)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LagOS");
            return Newer(await http.GetStringAsync(Api), current);
        }
        catch (Exception) { return null; } // no network is normal, not an error to show
    }

    public static string? Newer(string json, string current)
    {
        using var doc = JsonDocument.Parse(json);
        var tag = doc.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v', 'V');
        return Version.TryParse(tag, out var latest) && Version.TryParse(current, out var mine) && latest > mine ? tag : null;
    }
}
