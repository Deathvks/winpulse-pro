using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace WinPulseOptimizer.Tests;

public class LocalizationTests
{
    [Fact]
    public void ParseSerializeAndResolveLanguage_HandlesSystemAndExplicitModes()
    {
        Assert.Equal(AppLanguageMode.System, LocalizationManager.ParseMode(null));
        Assert.Equal(AppLanguageMode.System, LocalizationManager.ParseMode("System"));
        Assert.Equal(AppLanguageMode.Spanish, LocalizationManager.ParseMode("es"));
        Assert.Equal(AppLanguageMode.English, LocalizationManager.ParseMode("en"));

        Assert.Equal("System", LocalizationManager.SerializeMode(AppLanguageMode.System));
        Assert.Equal("es", LocalizationManager.SerializeMode(AppLanguageMode.Spanish));
        Assert.Equal("en", LocalizationManager.SerializeMode(AppLanguageMode.English));

        Assert.Equal(AppLanguage.Spanish, LocalizationManager.ResolveLanguage(AppLanguageMode.System, CultureInfo.GetCultureInfo("es-ES")));
        Assert.Equal(AppLanguage.English, LocalizationManager.ResolveLanguage(AppLanguageMode.System, CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(AppLanguage.English, LocalizationManager.ResolveLanguage(AppLanguageMode.System, CultureInfo.GetCultureInfo("fr-FR")));
        Assert.Equal(AppLanguage.Spanish, LocalizationManager.ResolveLanguage(AppLanguageMode.Spanish, CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(AppLanguage.English, LocalizationManager.ResolveLanguage(AppLanguageMode.English, CultureInfo.GetCultureInfo("es-ES")));
    }

    [Fact]
    public void SpanishAndEnglishDictionaries_HaveExactKeyParity()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string esPath = Path.Combine(repoRoot, "Localization", "Strings.es.xaml");
        string enPath = Path.Combine(repoRoot, "Localization", "Strings.en.xaml");

        var es = ReadDictionary(esPath);
        var en = ReadDictionary(enPath);

        Assert.True(es.Count > 50);
        Assert.Empty(es.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(es.Keys));
        Assert.All(es.Values, value => Assert.False(string.IsNullOrWhiteSpace(value)));
        Assert.All(en.Values, value => Assert.False(string.IsNullOrWhiteSpace(value)));
    }

    [Fact]
    public void AllDynamicStringResourcesInUiXaml_ExistInBothDictionaries()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var es = ReadDictionary(Path.Combine(repoRoot, "Localization", "Strings.es.xaml"));
        var en = ReadDictionary(Path.Combine(repoRoot, "Localization", "Strings.en.xaml"));

        var regex = new System.Text.RegularExpressions.Regex(@"\{DynamicResource\s+(Str_[A-Za-z0-9_]+)\}");
        var missing = new List<string>();
        foreach (string xamlFile in Directory.EnumerateFiles(Path.Combine(repoRoot, "UI"), "*.xaml"))
        {
            string content = File.ReadAllText(xamlFile);
            foreach (System.Text.RegularExpressions.Match match in regex.Matches(content))
            {
                string key = match.Groups[1].Value;
                if (!es.ContainsKey(key) || !en.ContainsKey(key))
                    missing.Add($"{Path.GetFileName(xamlFile)} -> {key}");
            }
        }

        Assert.Empty(missing.Distinct());
    }

    private static Dictionary<string, string> ReadDictionary(string path)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var doc = XDocument.Load(path);
        return doc.Root!
            .Elements()
            .ToDictionary(
                el => el.Attribute(x + "Key")!.Value,
                el => el.Value,
                StringComparer.Ordinal);
    }
}
