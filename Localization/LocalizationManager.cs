using System;
using System.Globalization;
using System.Linq;
using System.Windows;

namespace WinPulseOptimizer;

public enum AppLanguageMode { System, Spanish, English }
public enum AppLanguage { Spanish, English }

internal static class LocalizationManager
{
    private const string DictionaryMarker = "Localization/Strings.";

    internal static AppLanguageMode CurrentMode { get; private set; } = AppLanguageMode.System;
    internal static AppLanguage CurrentLanguage { get; private set; } = AppLanguage.Spanish;
    internal static event Action? LanguageApplied;

    internal static AppLanguageMode ParseMode(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "es" or "spanish" => AppLanguageMode.Spanish,
        "en" or "english" => AppLanguageMode.English,
        _ => AppLanguageMode.System
    };

    internal static string SerializeMode(AppLanguageMode mode) => mode switch
    {
        AppLanguageMode.Spanish => "es",
        AppLanguageMode.English => "en",
        _ => "System"
    };

    internal static AppLanguage ResolveLanguage(AppLanguageMode mode, CultureInfo? systemCulture = null) => mode switch
    {
        AppLanguageMode.Spanish => AppLanguage.Spanish,
        AppLanguageMode.English => AppLanguage.English,
        _ => string.Equals((systemCulture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName,
            "es", StringComparison.OrdinalIgnoreCase)
            ? AppLanguage.Spanish
            : AppLanguage.English
    };

    internal static string DictionaryRelativePath(AppLanguage language) =>
        language == AppLanguage.English ? "Localization/Strings.en.xaml" : "Localization/Strings.es.xaml";

    internal static void ApplyLanguage(AppLanguageMode mode, CultureInfo? systemCulture = null)
    {
        CurrentMode = mode;
        var resolved = ResolveLanguage(mode, systemCulture);
        CurrentLanguage = resolved;

        if (Application.Current?.Resources is { } resources)
        {
            var dict = new ResourceDictionary
            {
                Source = new Uri(DictionaryRelativePath(resolved), UriKind.Relative)
            };

            var existing = resources.MergedDictionaries.FirstOrDefault(d =>
                d.Source?.OriginalString.Contains(DictionaryMarker, StringComparison.OrdinalIgnoreCase) == true);
            if (existing != null)
            {
                int index = resources.MergedDictionaries.IndexOf(existing);
                resources.MergedDictionaries[index] = dict;
            }
            else
            {
                resources.MergedDictionaries.Add(dict);
            }
        }

        LanguageApplied?.Invoke();
    }

    internal static string Get(string key, string fallback) =>
        Application.Current?.TryFindResource(key) as string ?? fallback;

    internal static bool IsEnglish => CurrentLanguage == AppLanguage.English;
}
