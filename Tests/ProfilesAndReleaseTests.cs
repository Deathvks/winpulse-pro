using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace WinPulseOptimizer.Tests;

public class ProfilesAndReleaseTests
{
    [Fact]
    public void ParseNewerRelease_ReturnsReleaseOnlyWhenNewerStableSetupExists()
    {
        using var newerDoc = JsonDocument.Parse("""
            {
              "draft": false,
              "prerelease": false,
              "tag_name": "v1.2.0",
              "assets": [
                { "name": "WinPulseSetup.exe", "state": "uploaded", "size": 2500000 }
              ]
            }
            """);

        var release = GitHubReleaseChecker.ParseNewerRelease(newerDoc.RootElement, new Version(1, 1, 68));
        Assert.NotNull(release);
        Assert.Equal(new Version(1, 2, 0), release!.Version);

        var sameOrOlder = GitHubReleaseChecker.ParseNewerRelease(newerDoc.RootElement, new Version(1, 2, 0));
        Assert.Null(sameOrOlder);

        using var draftDoc = JsonDocument.Parse("""
            {
              "draft": true,
              "prerelease": false,
              "tag_name": "v1.3.0",
              "assets": [
                { "name": "WinPulseSetup.exe", "state": "uploaded", "size": 2500000 }
              ]
            }
            """);
        Assert.Null(GitHubReleaseChecker.ParseNewerRelease(draftDoc.RootElement, new Version(1, 1, 68)));
    }

    [Fact]
    public void GameProfileTransfer_RoundTripsExportAndRead()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"winpulse_test_{Guid.NewGuid():N}.json");
        try
        {
            var profile = new GameProfile(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "CS2 Competitivo",
                UsageProfile.GamingMax,
                OptimizerEngine.DefaultProfileAdjustments(UsageProfile.GamingMax),
                ["cs2"],
                PreferDedicatedGpu: true);

            GameProfileTransfer.Export(tempFile, [profile]);
            var loaded = GameProfileTransfer.Read(tempFile);

            var item = Assert.Single(loaded);
            Assert.Equal("CS2 Competitivo", item.Name);
            Assert.Equal(UsageProfile.GamingMax, item.PowerBase);
            Assert.Equal(["cs2"], item.Executables);
            Assert.True(item.PreferDedicatedGpu);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void IsStaleTraySettingsEntry_PrunesOnlyOldWinPulseCopies()
    {
        const string installed = @"C:\Program Files\WinPulse Pro\WinPulseOptimizer.exe";
        const string knownFolder = @"{6D809377-6AF0-444B-8957-A3773F02200E}\WinPulse Pro\WinPulseOptimizer.exe";

        Assert.False(WinPulseInstallation.IsStaleTraySettingsEntry(knownFolder, installed, installed));
        Assert.False(WinPulseInstallation.IsStaleTraySettingsEntry(installed, installed, installed));
        Assert.False(WinPulseInstallation.IsStaleTraySettingsEntry(@"C:\Windows\System32\notepad.exe", installed, installed));
        Assert.True(WinPulseInstallation.IsStaleTraySettingsEntry(
            @"C:\proyectos\optimizador\WinPulseOptimizer\bin\WinPulsePro-1.1.6\WinPulseOptimizer.exe",
            installed, installed));
    }

    [Fact]
    public void ResolveAutoStartExecutablePath_UsesAppExecutionAliasInStoreBuilds()
    {
        const string packageExe = @"C:\Program Files\WindowsApps\Deathvks.WinPulsePro_1.1.73.0_x64__abc\WinPulseOptimizer.exe";
        const string localAppData = @"C:\Users\Demo\AppData\Local";
        const string expectedAlias = @"C:\Users\Demo\AppData\Local\Microsoft\WindowsApps\WinPulseOptimizer.exe";

        string resolvedStoreAlias = StoreDistribution.ResolveAutoStartExecutablePath(
            packageExe, isStoreBuild: true, localAppData, path => string.Equals(path, expectedAlias, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(expectedAlias, resolvedStoreAlias);

        string fallbackStorePath = StoreDistribution.ResolveAutoStartExecutablePath(
            packageExe, isStoreBuild: true, localAppData, _ => false);
        Assert.Equal(packageExe, fallbackStorePath);

        string nonStorePath = StoreDistribution.ResolveAutoStartExecutablePath(
            packageExe, isStoreBuild: false, localAppData, _ => true);
        Assert.Equal(packageExe, nonStorePath);
    }

    [Fact]
    public void ShouldStackDashboardMetrics_StacksOnlyWhenContentWidthIsNarrow()
    {
        Assert.False(MainWindow.ShouldStackDashboardMetrics(0));
        Assert.True(MainWindow.ShouldStackDashboardMetrics(535));
        Assert.True(MainWindow.ShouldStackDashboardMetrics(679));
        Assert.False(MainWindow.ShouldStackDashboardMetrics(680));
        Assert.False(MainWindow.ShouldStackDashboardMetrics(880));
    }

    [Fact]
    public void ParseAutoStartTaskXml_DetectsEnabledAndDisabledTasks()
    {
        const string enabledXml = """
            <Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Settings>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
              </Settings>
            </Task>
            """;
        const string disabledXml = """
            <Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Settings>
                <Enabled>false</Enabled>
              </Settings>
            </Task>
            """;
        const string explicitEnabledXml = """
            <Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Settings>
                <Enabled>true</Enabled>
              </Settings>
            </Task>
            """;

        Assert.Equal("Enabled", OptimizerEngine.ParseAutoStartTaskXml(enabledXml));
        Assert.Equal("Disabled", OptimizerEngine.ParseAutoStartTaskXml(disabledXml));
        Assert.Equal("Enabled", OptimizerEngine.ParseAutoStartTaskXml(explicitEnabledXml));
    }

    [Fact]
    public void CleanupOptionsAndDirectories_ExcludeShaderCachesByDefault()
    {
        var defaults = CleanupOptions.SafeDefault;
        Assert.True(defaults.HasFlag(CleanupOptions.UserTemp));
        Assert.True(defaults.HasFlag(CleanupOptions.WindowsTemp));
        Assert.True(defaults.HasFlag(CleanupOptions.DnsCache));
        Assert.False(defaults.HasFlag(CleanupOptions.RecycleBin));
        Assert.False(defaults.HasFlag(CleanupOptions.ShaderCaches));
        Assert.False(defaults.HasFlag(CleanupOptions.TrimRam));

        const string localApp = @"C:\Users\Demo\AppData\Local";
        const string tempDir = @"C:\Users\Demo\AppData\Local\Temp";

        var safeDirs = OptimizerEngine.GetCleanupDirectories(defaults, localApp, tempDir);
        var onlyTemp = Assert.Single(safeDirs);
        Assert.Equal(tempDir, onlyTemp);

        var shaderDirs = OptimizerEngine.GetCleanupDirectories(CleanupOptions.ShaderCaches, localApp, tempDir);
        Assert.Equal(7, shaderDirs.Length);
        Assert.Contains(shaderDirs, d => d.EndsWith("D3DSCache", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(tempDir, shaderDirs);

        Assert.False(new SystemRequest(SystemAction.DiskMaintenance, Cleanup: CleanupOptions.DnsCache).RequiresAdministrator);
        Assert.True(new SystemRequest(SystemAction.DiskMaintenance, Cleanup: CleanupOptions.WindowsTemp).RequiresAdministrator);
    }

    [Fact]
    public void GlobalHotkeys_UsesUniqueBindingsAndTogglesGameStudyProfiles()
    {
        var bindings = GlobalHotkeys.Bindings;
        Assert.Equal(3, bindings.Length);
        Assert.Equal(bindings.Length, bindings.Select(b => b.Action).Distinct().Count());
        Assert.Equal(bindings.Length, bindings.Select(b => (b.Modifiers, b.VirtualKey)).Distinct().Count());

        Assert.Equal("ESTUDIAR", GlobalHotkeys.ResolveToggleProfileTarget("JUGAR"));
        Assert.Equal("JUGAR", GlobalHotkeys.ResolveToggleProfileTarget("ESTUDIAR"));
        Assert.Equal("JUGAR", GlobalHotkeys.ResolveToggleProfileTarget("CHILL"));
        Assert.Equal("JUGAR", GlobalHotkeys.ResolveToggleProfileTarget(""));
    }

    [Fact]
    public void GlobalHotkeys_ParsesValidatesBuildsCustomBindingsAndDetectsDuplicates()
    {
        Assert.True(GlobalHotkeys.TryParseChord("alt + shift + f9", out uint mods, out uint vk, out string norm));
        Assert.Equal("Alt+Shift+F9", norm);
        Assert.Equal(0x0001u | 0x0004u, mods);
        Assert.Equal(0x78u, vk);

        Assert.True(GlobalHotkeys.TryParseChord("control+win+num4", out _, out uint numVk, out string numNorm));
        Assert.Equal("Ctrl+Win+Num4", numNorm);
        Assert.Equal(0x64u, numVk);

        Assert.False(GlobalHotkeys.TryParseChord("G", out _, out _, out _));
        Assert.False(GlobalHotkeys.TryParseChord("Ctrl+Alt", out _, out _, out _));
        Assert.False(GlobalHotkeys.TryParseChord("Ctrl+UnknownKey", out _, out _, out _));
        Assert.False(GlobalHotkeys.TryParseChord("", out _, out _, out _));

        Assert.True(GlobalHotkeys.TryFormatWpfEvent(
            System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt,
            System.Windows.Input.Key.System,
            System.Windows.Input.Key.F10,
            out string wpfChord));
        Assert.Equal("Ctrl+Alt+F10", wpfChord);

        Assert.False(GlobalHotkeys.TryFormatWpfEvent(
            System.Windows.Input.ModifierKeys.Control,
            System.Windows.Input.Key.LeftCtrl,
            System.Windows.Input.Key.None,
            out _));

        var custom = GlobalHotkeys.BuildBindings(new System.Collections.Generic.Dictionary<string, string>
        {
            ["ToggleGameStudy"] = "ctrl+shift+f8",
            ["AutoCloseBackground"] = "invalid-chord"
        });
        Assert.Equal("Ctrl+Shift+F8", custom.Single(b => b.Action == GlobalHotkeyAction.ToggleGameStudy).DisplayChord);
        Assert.Equal("Ctrl+Alt+B", custom.Single(b => b.Action == GlobalHotkeyAction.AutoCloseBackground).DisplayChord);
        Assert.Empty(GlobalHotkeys.FindDuplicateChords(custom));

        var dup = GlobalHotkeys.BuildBindings(new System.Collections.Generic.Dictionary<string, string>
        {
            ["ToggleGameStudy"] = "Ctrl+Alt+B"
        });
        Assert.Equal(["Ctrl+Alt+B"], GlobalHotkeys.FindDuplicateChords(dup));
    }

    [Fact]
    public void SettingsBackup_RoundTripsAndSanitizesHotkeysAndLists()
    {
        var source = new AuditStore
        {
            ThemeMode = "Dark",
            LanguageMode = "en",
            AutoGameSwitch = false,
            AutoCloseAppsOnGame = true,
            GlobalHotkeysEnabled = true,
            GlobalHotkeys = new System.Collections.Generic.Dictionary<string, string>
            {
                ["ToggleGameStudy"] = "ctrl + shift + f9",
                ["AutoCloseBackground"] = "InvalidChord"
            },
            IncludedGameExecutables = ["cs2.exe", "CS2.EXE", " "],
            ExcludedBackgroundExecutables = ["spotify.exe"],
            GameProfiles = [new GameProfile(Guid.NewGuid(), Guid.NewGuid(), "CS2", UsageProfile.GamingMax, OptimizerEngine.DefaultProfileAdjustments(UsageProfile.GamingMax), ["cs2.exe"], PreferDedicatedGpu: true)]
        };

        string json = SettingsBackup.Serialize(SettingsBackup.CreateSnapshot(source, "1.1.77"));
        var parsed = SettingsBackup.TryDeserialize(json, out string error);
        Assert.NotNull(parsed);
        Assert.Equal("", error);

        var target = new AuditStore();
        SettingsBackup.ApplyToStore(parsed!, target);
        Assert.Equal("Dark", target.ThemeMode);
        Assert.Equal("en", target.LanguageMode);
        Assert.False(target.AutoGameSwitch);
        Assert.True(target.AutoCloseAppsOnGame);
        Assert.Equal(["cs2.exe"], target.IncludedGameExecutables);
        Assert.Single(target.GameProfiles);
        Assert.Equal("Ctrl+Shift+F9", target.GlobalHotkeys!["ToggleGameStudy"]);
        Assert.False(target.GlobalHotkeys.ContainsKey("AutoCloseBackground"));

        Assert.Null(SettingsBackup.TryDeserialize("""{"FormatVersion": 99}""", out string verErr));
        Assert.Contains("99", verErr);
    }

    [Fact]
    public void BenchmarkReportExporter_FormatsMarkdownWithDeltaAndTemperatureSafety()
    {
        var now = DateTimeOffset.UtcNow;
        var a = new GameMeasurement("cs2", "Dust2", "Estudiar", 60, true, 6000, 100.0, 62.5, 9.8, 12.4, 15.2, now,
            new GameGpuTemperature("RTX 4060", 60, 72.0, 78.0));
        var b = new GameMeasurement("cs2", "Dust2", "Jugar", 60, true, 7200, 120.0, 74.0, 8.2, 10.1, 13.0, now.AddMinutes(2),
            new GameGpuTemperature("RTX 4060", 60, 70.0, 75.0));
        var cmp = new GameComparison(Guid.NewGuid(), a, b);

        string md = BenchmarkReportExporter.FormatGameComparisonMarkdown(cmp, english: true);
        Assert.Contains("WinPulse Pro · A/B Benchmark", md);
        Assert.Contains("cs2.exe", md);
        Assert.Contains("Dust2", md);
        Assert.Contains("+20", md);
        Assert.Contains("-2", md);
        Assert.Contains("Average FPS", md);

        string esMd = BenchmarkReportExporter.FormatGameComparisonMarkdown(cmp, english: false);
        Assert.Contains("FPS medios", esMd);
    }
}
