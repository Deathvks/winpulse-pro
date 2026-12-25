using System;
using System.IO;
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
}
