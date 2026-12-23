namespace WindowsOptimizer.App.Services;

using System.Text.Json;

/// <summary>The exported settings: a JSON list with the Ids of the switches that are on. It never carries commands or registry values.</summary>
public static class TweakFile
{
    private sealed record Content(string? App, int Version, string[]? Tweaks);

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string Write(IEnumerable<string> ids) => JsonSerializer.Serialize(new Content("LagOS", 1, ids.ToArray()), Options);

    /// <summary>Unknown counts Ids this version does not have. Throws FormatException when it is not a LagOS file.</summary>
    public static (IReadOnlyList<SystemTweak> Tweaks, int Unknown) Read(string json)
    {
        Content? file;
        try { file = JsonSerializer.Deserialize<Content>(json, Options); }
        catch (JsonException) { file = null; }
        if (file is not { App: "LagOS", Tweaks: not null }) throw new FormatException("El archivo no es una exportación de ajustes de LagOS.");
        if (file.Version != 1) throw new FormatException("El archivo es de una versión más nueva de LagOS. Actualiza la app.");

        var ids = file.Tweaks.Distinct().ToList();
        var known = SystemTweaks.All.Where(t => ids.Contains(t.Id)).ToList();
        return (known, ids.Count - known.Count);
    }
}
