using System;
using System.Collections.Generic;
using Xunit;

namespace WinPulseOptimizer.Tests;

public class MonitoringAndRulesTests
{
    [Fact]
    public void ParseNvidiaTelemetry_ParsesValidCsvLine()
    {
        var gpu = HardwareMonitor.ParseNvidiaTelemetry("NVIDIA GeForce RTX 4060 Laptop GPU, 58, 2048, 8192, 42, 1890");
        Assert.Equal("NVIDIA GeForce RTX 4060 Laptop GPU", gpu.Name);
        Assert.Equal(58, gpu.TempC);
        Assert.Equal(2.0, gpu.UsedVramGb);
        Assert.Equal(8.0, gpu.TotalVramGb);
        Assert.Equal(42, gpu.LoadPercent);
        Assert.Equal(1890, gpu.ClockMhz);
    }

    [Fact]
    public void ParseNvidiaTelemetry_ReturnsUnavailableOnMalformedOutput()
    {
        var gpu = HardwareMonitor.ParseNvidiaTelemetry("NVIDIA-SMI has failed");
        Assert.Null(gpu.Name);
        Assert.Null(gpu.TempC);
    }

    [Fact]
    public void GameRuleMatching_NormalizesAndRespectsDenyOverAllow()
    {
        Assert.Equal("cs2", HardwareMonitor.NormalizeExecutableName(@"  ""C:\Games\cs2.EXE""  "));

        var allow = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mygame" };
        var deny = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "cs2" };

        Assert.False(HardwareMonitor.MatchGameRule("cs2", allow, deny));
        Assert.True(HardwareMonitor.MatchGameRule("mygame", allow, deny));
        Assert.Null(HardwareMonitor.MatchGameRule("notepad", allow, deny));
    }

    [Fact]
    public void PathAndProcessProtectionChecks_RejectSystemAndGameDirs()
    {
        Assert.False(HardwareMonitor.CanAdjustBackgroundMemory("svchost"));
        Assert.False(HardwareMonitor.CanAdjustBackgroundMemory("cs2"));
        Assert.True(HardwareMonitor.CanAdjustBackgroundMemory("chrome"));

        Assert.True(HardwareMonitor.IsGameInstallPath(@"D:\SteamLibrary\steamapps\common\Game\game.exe"));
        Assert.False(HardwareMonitor.IsGameInstallPath(@"C:\Program Files\App\app.exe"));

        Assert.False(ProcessResourceMonitor.IsEligibleAppPath(@"C:\Windows\System32\notepad.exe"));
        Assert.False(ProcessResourceMonitor.IsEligibleAppPath(@"C:\Program Files\WindowsApps\App\app.exe"));
        Assert.True(ProcessResourceMonitor.IsEligibleAppPath(@"C:\Program Files\App\app.exe"));

        var empty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.True(ProcessResourceMonitor.IsCloseableAppCandidate("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", empty, "Code", "cs2"));
        Assert.False(ProcessResourceMonitor.IsCloseableAppCandidate("discord", @"C:\Users\dylan\AppData\Local\Discord\Discord.exe", empty, "Code", "cs2"));
        Assert.False(ProcessResourceMonitor.IsCloseableAppCandidate("cs2", @"D:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", empty, "Code", "cs2"));
        Assert.False(ProcessResourceMonitor.IsCloseableAppCandidate("Code", @"C:\Program Files\Microsoft VS Code\Code.exe", empty, "Code", "cs2"));
        Assert.False(ProcessResourceMonitor.IsCloseableAppCandidate("obs64", @"C:\Program Files\obs-studio\bin\64bit\obs64.exe", empty, "Code", "cs2"));

        var groups = new[]
        {
            new CloseableAppGroup("chrome", [new(1, 10, true)], 420.5, IsMinimized: true, IsForeground: false),
            new CloseableAppGroup("msedge", [new(2, 11, true)], 280.0, IsMinimized: false, IsForeground: false),
            new CloseableAppGroup("Code", [new(3, 12, true)], 510.0, IsMinimized: true, IsForeground: true),
            new CloseableAppGroup("notepad", [new(4, 13, true)], 32.0, IsMinimized: true, IsForeground: false)
        };
        var selected = ProcessResourceMonitor.SelectAutoCloseGroups(groups);
        var single = Assert.Single(selected);
        Assert.Equal("chrome", single.ProcessName);
    }

    [Fact]
    public void InstalledGameScanner_ParsesSteamManifestsAndFiltersHelpers()
    {
        const string libraryVdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Program Files (x86)\\Steam"
                }
                "1"
                {
                    "path"		"D:\\SteamLibrary"
                }
            }
            """;
        var libraries = InstalledGameScanner.ParseSteamLibraryFolders(libraryVdf);
        Assert.Equal(2, libraries.Length);
        Assert.Contains(@"D:\SteamLibrary", libraries);

        const string acf = """
            "AppState"
            {
                "appid"		"730"
                "name"		"Counter-Strike 2"
                "installdir"	"Counter-Strike Global Offensive"
            }
            """;
        var (name, installDir) = InstalledGameScanner.ParseSteamAppManifest(acf);
        Assert.Equal("Counter-Strike 2", name);
        Assert.Equal("Counter-Strike Global Offensive", installDir);

        Assert.True(InstalledGameScanner.IsExcludedHelperExecutable("UnityCrashHandler64.exe"));
        Assert.True(InstalledGameScanner.IsExcludedHelperExecutable("unins000.exe"));
        Assert.True(InstalledGameScanner.IsExcludedHelperExecutable("EasyAntiCheat_EOS_Setup.exe"));
        Assert.False(InstalledGameScanner.IsExcludedHelperExecutable("cs2.exe"));

        int shippingScore = InstalledGameScanner.ScoreExecutableCandidate(@"Binaries\Win64\FortniteClient-Win64-Shipping.exe", "Fortnite", 80L * 1024 * 1024);
        int helperScore = InstalledGameScanner.ScoreExecutableCandidate("CrashReportClient.exe", "Fortnite", 5L * 1024 * 1024);
        Assert.True(shippingScore > helperScore);
    }

    [Fact]
    public void InterpretBatteryFlag_DistinguishesPresentAbsentAndUnknown()
    {
        Assert.False(HardwareMonitor.InterpretBatteryFlag(128)); // No system battery
        Assert.True(HardwareMonitor.InterpretBatteryFlag(1));    // High battery
        Assert.Null(HardwareMonitor.InterpretBatteryFlag(255));  // Unknown status
    }

    [Fact]
    public void ChooseAutomaticProfile_AppliesGameAndBatteryPriorityRules()
    {
        Assert.Null(MainWindow.ChooseAutomaticProfile(null, true, true, true));
        Assert.Equal("JUGAR", MainWindow.ChooseAutomaticProfile(true, gameDetected: true, allowGameOnBattery: false, chillOnBattery: true));
        Assert.Equal("CHILL", MainWindow.ChooseAutomaticProfile(false, gameDetected: true, allowGameOnBattery: false, chillOnBattery: true));
        Assert.Equal("JUGAR", MainWindow.ChooseAutomaticProfile(false, gameDetected: true, allowGameOnBattery: true, chillOnBattery: true));
    }

    [Fact]
    public void ReadRules_ParsesAndDeduplicatesValidEntries()
    {
        var parsed = MainWindow.ReadRules("cs2.exe\nVALORANT-Win64-Shipping; CS2.EXE \n");
        Assert.Equal(2, parsed.Length);
        Assert.Equal("cs2", parsed[0]);
        Assert.Equal("VALORANT-Win64-Shipping", parsed[1]);
    }

    [Fact]
    public void PresentMonDetection_FiltersConsoleExecutableAndBuildsSearchDirectories()
    {
        Assert.True(PerformanceBenchmarks.IsConsolePresentMonFileName("PresentMon.exe"));
        Assert.True(PerformanceBenchmarks.IsConsolePresentMonFileName("PresentMon-2.3.1-x64.exe"));
        Assert.True(PerformanceBenchmarks.IsConsolePresentMonFileName(@"C:\Tools\PresentMon-2.3.0-x64.exe"));
        Assert.False(PerformanceBenchmarks.IsConsolePresentMonFileName("PresentMonUI.exe"));
        Assert.False(PerformanceBenchmarks.IsConsolePresentMonFileName("PresentMonSetup.exe"));
        Assert.False(PerformanceBenchmarks.IsConsolePresentMonFileName("PresentMonService.exe"));
        Assert.False(PerformanceBenchmarks.IsConsolePresentMonFileName("PresentMonInstaller.exe"));
        Assert.False(PerformanceBenchmarks.IsConsolePresentMonFileName("PresentMonTray.exe"));
        Assert.False(PerformanceBenchmarks.IsConsolePresentMonFileName("unins000.exe"));
        Assert.False(PerformanceBenchmarks.IsConsolePresentMonFileName("notepad.exe"));

        var dirs = PerformanceBenchmarks.BuildPresentMonSearchDirectories(
            pathEnv: @"C:\Tools;C:\Program Files\Intel\PresentMon;",
            localAppData: @"C:\Users\Test\AppData\Local",
            programFiles: @"C:\Program Files",
            programFilesX86: @"C:\Program Files (x86)",
            userDownloads: @"C:\Users\Test\Downloads",
            appBaseDir: @"C:\Apps\WinPulse");

        Assert.Contains(@"C:\Apps\WinPulse", dirs);
        Assert.Contains(@"C:\Users\Test\AppData\Local\WinPulseOptimizer\PresentMon", dirs);
        Assert.Contains(@"C:\Users\Test\AppData\Local\Microsoft\WinGet\Links", dirs);
        Assert.Contains(@"C:\Program Files\Intel\PresentMon", dirs);
        Assert.Contains(@"C:\Program Files\PresentMon", dirs);
        Assert.Contains(@"C:\Program Files (x86)\Intel\PresentMon", dirs);
        Assert.Contains(@"C:\Users\Test\Downloads", dirs);
        Assert.Contains(@"C:\Tools", dirs);
        Assert.Equal(dirs.Length, new HashSet<string>(dirs, StringComparer.OrdinalIgnoreCase).Count);
    }

    [Fact]
    public void UiFormatters_RenderMemoryTrimAndProcessDeltaAccurately()
    {
        var result = new MemoryTrimResult(40, 12, 8UL * 1_073_741_824, 7UL * 1_073_741_824);
        string text = MainWindow.DescribeMemoryTrim(result);
        Assert.Contains("8,00", text.Replace('.', ','));
        Assert.Contains("1024", text.Replace(".", "").Replace(",", ""));

        Assert.Equal("3 más", MainWindow.FormatProcessDelta(10, 13));
        Assert.Equal("2 menos", MainWindow.FormatProcessDelta(10, 8));
        Assert.Equal("sin cambio", MainWindow.FormatProcessDelta(10, 10));
    }
}
