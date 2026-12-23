namespace WindowsOptimizer.Tests;

using System.Text.RegularExpressions;
using WindowsOptimizer.App.Converters;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.Core.Models;
using Xunit;

/// <summary>The language is global, so nothing else may run at the same time.</summary>
[CollectionDefinition(nameof(LangTests), DisableParallelization = true)]
public class LangCollection { }

[Collection(nameof(LangTests))]
public sealed class LangTests : IDisposable
{
    public LangTests() => Lang.Use(Lang.English);
    public void Dispose() => Lang.Use(Lang.Spanish);

    [Theory]
    [InlineData("Aplicando: Modo de juego...", "Applying: Game Mode...")]
    [InlineData("Ajustes activados: 2 de 3. Reinicia el equipo para que todos hagan efecto.", "Settings turned on: 2 of 3. Restart the PC so all of them take effect.")]
    [InlineData("Hay que reiniciar el equipo. La mejora no está garantizada.", "Restart the PC to apply it. The improvement is not guaranteed.")]
    [InlineData("Modo de juego, Desactivar Teredo y 4 más", "Game Mode, Turn off Teredo and 4 more")]
    [InlineData(" copia(s) de seguridad ", " backup(s) ")]
    [InlineData("chrome.exe", "chrome.exe")]
    [InlineData("", "")]
    public void Translates_fixed_texts_templates_and_lists(string spanish, string english) => Assert.Equal(english, Lang.T(spanish));

    [Fact]
    public void Spanish_leaves_everything_as_it_is()
    {
        Lang.Use(Lang.Spanish);
        Assert.Equal("Modo de juego", Lang.T("Modo de juego"));
    }

    [Fact]
    public void Everything_in_the_catalogues_has_a_translation()
    {
        var texts = SystemTweaks.Every.SelectMany(t => new[] { t.Group, t.Title, t.Description, t.Warning, t.Note })
            .Concat(KnownServices.Definitions.SelectMany(s => new[] { s.Description, s.RecommendationReason }))
            .Concat(KnownPrivacySettings.Definitions.SelectMany(p => new[] { p.Name, p.Description, p.Category }))
            .Concat(StoreApps.All.SelectMany(a => new[] { a.Name, a.Description, a.Warning }))
            .Concat(ScheduledJobs.All.SelectMany(j => new[] { j.Title, j.Description })).Concat(ScheduledJobs.Frequencies);
        var spanish = new Regex(@"[áéíóúñ¿¡«]|\b(de|el|la|los|las|un|una|en|para|por|que|se|tu|del|sin|con|y)\b", RegexOptions.IgnoreCase);
        Assert.Empty(texts.Where(t => !string.IsNullOrEmpty(t)).Distinct().Where(t => spanish.IsMatch(Lang.T(t))).Select(t => $"{t} => {Lang.T(t)}"));
    }

    /// <summary>A translated text goes through T again when it is drawn; it must not change a second time.</summary>
    [Fact]
    public void Translating_twice_gives_the_same_text() =>
        Assert.Empty(SystemTweaks.Every.SelectMany(t => new[] { t.Group, t.Title, t.Description, t.Note ?? "" }).Select(Lang.T).Where(t => Lang.T(t) != t));

    [Fact]
    public void No_key_or_value_has_spaces_at_its_edges()
    {
        using var file = typeof(Lang).Assembly.GetManifestResourceStream("en.json")!;
        Assert.DoesNotContain(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(file)!,
            e => e.Key != e.Key.Trim() || e.Value != e.Value.Trim());
    }

    [Theory]
    [InlineData("Programada: Cada día a las 03:00 · próxima: 23-12-2026 3:00 · aún no se ha ejecutado", "Scheduled: Every day at 03:00 · next: 23-12-2026 3:00 · has not run yet")]
    [InlineData("Programada: Al iniciar sesión · última: 22-12-2026 3:00 (código 2)", "Scheduled: At sign-in · last: 22-12-2026 3:00 (code 2)")]
    [InlineData("Servicios reactivados: 10\nAjustes devueltos a como estaban.", "Services turned back on: 10\nSettings returned to how they were.")]
    [InlineData("•  Plan de energía: Equilibrado", "•  Power plan: Balanced")]
    [InlineData("Deshaciendo 2 de 9: Sin transparencias...", "Undoing 2 of 9: No transparency...")]
    [InlineData("Cada cambio volverá a como estaba antes de LagOS:\n\n• Sin transparencias\n• y 3 más\n\nLas apps desinstaladas y los archivos borrados no vuelven.",
        "Each change goes back to how it was before LagOS:\n\n• No transparency\n• and 3 more\n\nUninstalled apps and deleted files do not come back.")]
    [InlineData("Ajustes que LagOS volvió a aplicar: 4. Reinicia el equipo para que todo haga efecto.", "Settings that LagOS applied again: 4. Restart the PC so everything takes effect.")]
    [InlineData("Servicios desactivados: 9 (1 fallaron)\nAjustes aplicados: 8 de 9", "Services turned off: 9 (1 failed)\nSettings applied: 8 of 9")]
    [InlineData("Error: El archivo no es una copia de seguridad de LagOS.", "Error: This file is not a LagOS backup.")]
    public void Translates_composed_texts(string spanish, string english) => Assert.Equal(english, Lang.T(spanish));

    [Fact]
    public void Translates_a_warning_behind_its_title()
    {
        var warning = SystemTweaks.All.Single(t => t.Title == "Desactivar BitLocker").Warning!;
        Assert.Equal("⚠ Turn off BitLocker: " + Lang.T(warning), Lang.T("⚠ Desactivar BitLocker: " + warning));
    }

    [Fact]
    public void Every_enum_value_has_a_label_and_every_label_a_translation()
    {
        var names = Enum.GetNames<BackupType>().Concat(Enum.GetNames<RestorePointStatus>())
            .Concat(Enum.GetNames<ChangeType>()).Concat(Enum.GetNames<PrivacySettingScope>());
        Assert.All(names, n => Assert.Contains(n, EnumLabelConverter.Labels.Keys));
        using var file = typeof(Lang).Assembly.GetManifestResourceStream("en.json")!;
        var english = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(file)!;
        Assert.All(EnumLabelConverter.Labels.Values, v => Assert.Contains(v, english.Keys));
    }
}
