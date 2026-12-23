namespace WindowsOptimizer.App.Services;

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;

/// <summary>
/// The app is written in Spanish. In English, every text is looked up in Languages/en.json just as it reaches the screen,
/// so the rest of the code does not know about languages. A text missing from the file stays in Spanish.
/// </summary>
public static class Lang
{
    /// <summary>Values of the "Language" setting.</summary>
    public const string Auto = "auto", Spanish = "es", English = "en";

    private static readonly string[] Separators = { "\n", "• ", "⚠ ", " · ", ": ", ", " };
    private static readonly ConcurrentDictionary<string, string> Cache = new();
    private static Dictionary<string, string> _exact = new();
    private static List<(Regex Pattern, string Text)> _templates = new();

    public static bool IsEnglish { get; private set; }

    public static void Use(string setting)
    {
        IsEnglish = setting == English || (setting != Spanish && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "es");
        Cache.Clear();
        if (!IsEnglish || _exact.Count > 0) return;

        using var file = typeof(Lang).Assembly.GetManifestResourceStream("en.json")!;
        _exact = JsonSerializer.Deserialize<Dictionary<string, string>>(file)!;
        // "{0} de {1}" becomes a pattern. The ones with more fixed text go first because they are more specific.
        _templates = _exact.Where(e => e.Key.Contains("{0}") && Regex.Replace(e.Key, @"\{\d+\}", "").Count(char.IsLetter) > 1)
            .OrderByDescending(e => Regex.Replace(e.Key, @"\{\d+\}", "").Length)
            .Select(e => (new Regex("^" + Regex.Replace(Regex.Escape(e.Key), @"\\\{(\d+)}", "(?<h$1>.*?)") + "$", (e.Key.Contains('\n') ? RegexOptions.Singleline : RegexOptions.None) | RegexOptions.CultureInvariant), e.Value))
            .ToList();
    }

    /// <summary>The text in the chosen language.</summary>
    public static string T(string? text)
    {
        if (!IsEnglish || string.IsNullOrWhiteSpace(text)) return text ?? "";
        if (_exact.TryGetValue(text, out var exact)) return exact;
        if (Cache.Count > 5000) Cache.Clear(); // live figures would make it grow for ever
        return Cache.GetOrAdd(text, Translate);
    }

    private static string Translate(string text)
    {
        var core = text.Trim();
        if (core.Length != text.Length)
        {
            var start = text.IndexOf(core, StringComparison.Ordinal);
            return text[..start] + T(core) + text[(start + core.Length)..];
        }
        foreach (var (pattern, translation) in _templates)
            if (pattern.Match(text) is { Success: true } m)
                return Regex.Replace(translation, @"\{(\d+)\}", hole => T(m.Groups["h" + hole.Groups[1].Value].Value));

        // A list, or "title: reason": split once at the strongest separator, each side on its own
        foreach (var separator in Separators)
            if (text.IndexOf(separator, StringComparison.Ordinal) is var at and >= 0)
                return T(text[..at]) + separator + T(text[(at + separator.Length)..]);
        return text;
    }

    /// <summary>Makes every text of every window go through <see cref="T"/>. Call once, before the first window.</summary>
    public static void TranslateScreens()
    {
        // SizeChanged reaches class handlers for every element the first time it is laid out; Loaded does not.
        if (IsEnglish) EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(OnFirstLayout));
    }

    /// <summary>Gives screen readers a name for buttons made of an icon and a text, or of an icon alone. In both languages.</summary>
    public static void NameButtons() =>
        EventManager.RegisterClassHandler(typeof(ButtonBase), FrameworkElement.SizeChangedEvent,
            new SizeChangedEventHandler((sender, _) => NameButton((ButtonBase)sender)));

    public static void NameButton(ButtonBase button)
    {
        if (DependencyPropertyHelper.GetValueSource(button, AutomationProperties.NameProperty).BaseValueSource != BaseValueSource.Default) return;
        if (button.Content is Panel panel && FirstText(panel) is { } text) // bound, so it follows later changes and translations
            button.SetBinding(AutomationProperties.NameProperty, new Binding("Text") { Source = text });
        else if (button.Content is not (string or TextBlock) && button.ToolTip is string tip)
            button.SetValue(AutomationProperties.NameProperty, T(tip));
    }

    private static TextBlock? FirstText(DependencyObject parent) =>
        parent as TextBlock ?? LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().Select(FirstText).FirstOrDefault(t => t != null);

    private static readonly DependencyProperty SourceTextProperty =
        DependencyProperty.RegisterAttached("SourceText", typeof(string), typeof(Lang), new PropertyMetadata(null, OnTextChanged));

    private static void OnFirstLayout(object sender, SizeChangedEventArgs e)
    {
        var name = AutomationProperties.GetName((DependencyObject)sender);
        if (!string.IsNullOrEmpty(name) && T(name) is var spoken && spoken != name)
            ((DependencyObject)sender).SetCurrentValue(AutomationProperties.NameProperty, spoken);

        if (sender is not TextBlock block || BindingOperations.IsDataBound(block, SourceTextProperty)) return;
        var runs = LogicalTreeHelper.GetChildren(block).OfType<Run>().ToList();
        if (runs.Count == 0) Watch(block);
        foreach (var run in runs)
            if (!BindingOperations.IsDataBound(run, SourceTextProperty)) Watch(run);
    }

    // A binding to its own Text, so later changes are translated too and nothing keeps the element alive.
    private static void Watch(DependencyObject element) =>
        BindingOperations.SetBinding(element, SourceTextProperty, new Binding("Text") { RelativeSource = RelativeSource.Self, Mode = BindingMode.OneWay });

    private static void OnTextChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        var translated = T((string?)e.NewValue);
        if (translated != (string?)e.NewValue && e.NewValue != null)
            element.SetCurrentValue(element is Run ? Run.TextProperty : TextBlock.TextProperty, translated);
    }
}
