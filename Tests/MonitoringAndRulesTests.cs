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
    public void CoreIsolationMonitor_EvaluatesVbsAndMemoryIntegrityStatesAccurately()
    {
        var bothRunning = CoreIsolationMonitor.Evaluate(wmiVbsStatus: 2, wmiRunningServices: [1, 2], regVbsEnabled: 1, regHvciEnabled: 1);
        Assert.Equal(IsolationFeatureState.Running, bothRunning.Vbs);
        Assert.Equal(IsolationFeatureState.Running, bothRunning.MemoryIntegrity);
        Assert.True(bothRunning.HasPerformanceImpact);
        Assert.False(bothRunning.PendingReboot);

        var vbsOnly = CoreIsolationMonitor.Evaluate(wmiVbsStatus: 2, wmiRunningServices: [1], regVbsEnabled: 1, regHvciEnabled: 0);
        Assert.Equal(IsolationFeatureState.Running, vbsOnly.Vbs);
        Assert.Equal(IsolationFeatureState.Off, vbsOnly.MemoryIntegrity);
        Assert.True(vbsOnly.HasPerformanceImpact);

        var pendingReboot = CoreIsolationMonitor.Evaluate(wmiVbsStatus: 0, wmiRunningServices: [], regVbsEnabled: 1, regHvciEnabled: 1);
        Assert.Equal(IsolationFeatureState.EnabledPendingReboot, pendingReboot.Vbs);
        Assert.Equal(IsolationFeatureState.EnabledPendingReboot, pendingReboot.MemoryIntegrity);
        Assert.False(pendingReboot.HasPerformanceImpact);
        Assert.True(pendingReboot.PendingReboot);

        var off = CoreIsolationMonitor.Evaluate(wmiVbsStatus: 0, wmiRunningServices: [], regVbsEnabled: 0, regHvciEnabled: 0);
        Assert.Equal(IsolationFeatureState.Off, off.Vbs);
        Assert.Equal(IsolationFeatureState.Off, off.MemoryIntegrity);
        Assert.False(off.HasPerformanceImpact);
        Assert.False(off.PendingReboot);

        var unknown = CoreIsolationMonitor.Evaluate(wmiVbsStatus: null, wmiRunningServices: null, regVbsEnabled: null, regHvciEnabled: null);
        Assert.Equal(IsolationFeatureState.Unknown, unknown.Vbs);
        Assert.Equal(IsolationFeatureState.Unknown, unknown.MemoryIntegrity);
        Assert.False(unknown.HasPerformanceImpact);
    }

    [Fact]
    public void DisplayRefreshMonitor_DetectsBelowMaxRefreshRateWithoutFalsePositives()
    {
        var lowHz = DisplayRefreshMonitor.Evaluate("Monitor Gaming", 1920, 1080, 60, [60, 120, 144, 165], isPrimary: true);
        Assert.Equal(165, lowHz.MaxHz);
        Assert.True(lowHz.IsBelowMax);

        var ntscNear60 = DisplayRefreshMonitor.Evaluate("TV", 3840, 2160, 59, [59, 60]);
        Assert.Equal(60, ntscNear60.MaxHz);
        Assert.False(ntscNear60.IsBelowMax);

        var maxHz = DisplayRefreshMonitor.Evaluate("Panel 144Hz", 2560, 1440, 144, [60, 120, 144]);
        Assert.Equal(144, maxHz.MaxHz);
        Assert.False(maxHz.IsBelowMax);

        var emptyModes = DisplayRefreshMonitor.Evaluate("Desconocido", 1920, 1080, 60, []);
        Assert.Equal(60, emptyModes.MaxHz);
        Assert.False(emptyModes.IsBelowMax);
    }

    [Fact]
    public void GamingOverlayMonitor_EvaluatesOverlayAndNotificationStatesAccurately()
    {
        var optimal = GamingOverlayMonitor.Evaluate(
            regUseNexusForGameBar: 0, regShowStartupPanel: 0,
            regToastEnabled: 0, regGlobalToastsEnabled: 1, qunsState: 5);
        Assert.Equal(OverlayFeatureState.Disabled, optimal.GameBarOverlay);
        Assert.Equal(NotificationState.Suppressed, optimal.Notifications);
        Assert.False(optimal.HasPopupRisk);
        Assert.False(optimal.HasOverlayOverhead);

        var risky = GamingOverlayMonitor.Evaluate(
            regUseNexusForGameBar: 1, regShowStartupPanel: 1,
            regToastEnabled: 1, regGlobalToastsEnabled: 1, qunsState: 5);
        Assert.Equal(OverlayFeatureState.Enabled, risky.GameBarOverlay);
        Assert.Equal(NotificationState.Allowed, risky.Notifications);
        Assert.True(risky.HasPopupRisk);
        Assert.True(risky.HasOverlayOverhead);

        var dndQuiet = GamingOverlayMonitor.Evaluate(
            regUseNexusForGameBar: 0, regShowStartupPanel: 0,
            regToastEnabled: 1, regGlobalToastsEnabled: 1, qunsState: 6); // QUNS_QUIET_TIME
        Assert.Equal(NotificationState.Suppressed, dndQuiet.Notifications);
        Assert.False(dndQuiet.HasPopupRisk);

        var unknown = GamingOverlayMonitor.Evaluate(null, null, null, null, null);
        Assert.Equal(OverlayFeatureState.Unknown, unknown.GameBarOverlay);
        Assert.Equal(NotificationState.Unknown, unknown.Notifications);
    }

    [Fact]
    public void HardwareTuningMonitor_EvaluatesRamProfilesAndRebarSizesAccurately()
    {
        ulong sixteenGb = 16UL * 1_073_741_824;

        var ddr4Default = HardwareTuningMonitor.EvaluateRam([
            new RamModuleReading(sixteenGb, 26, 3200, 2133),
            new RamModuleReading(sixteenGb, 26, 3200, 2133)
        ]);
        Assert.Equal("DDR4", ddr4Default.Generation);
        Assert.Equal(32.0, ddr4Default.TotalGb);
        Assert.Equal(2133, ddr4Default.ActualSpeedMt);
        Assert.True(ddr4Default.PossibleDefaultProfile);

        var ddr4Xmp = HardwareTuningMonitor.EvaluateRam([
            new RamModuleReading(sixteenGb, 26, 3200, 3200),
            new RamModuleReading(sixteenGb, 26, 3200, 3200)
        ]);
        Assert.False(ddr4Xmp.PossibleDefaultProfile);

        var ddr5Default = HardwareTuningMonitor.EvaluateRam([
            new RamModuleReading(sixteenGb, 34, 4800, 4800)
        ]);
        Assert.Equal("DDR5", ddr5Default.Generation);
        Assert.True(ddr5Default.PossibleDefaultProfile);

        var ddr5Expo = HardwareTuningMonitor.EvaluateRam([
            new RamModuleReading(sixteenGb, 34, 6000, 6000)
        ]);
        Assert.False(ddr5Expo.PossibleDefaultProfile);

        var emptyRam = HardwareTuningMonitor.EvaluateRam([]);
        Assert.Equal(0, emptyRam.ModuleCount);
        Assert.False(emptyRam.PossibleDefaultProfile);

        Assert.Equal(RebarState.Enabled, HardwareTuningMonitor.EvaluateRebarFromBarSize(8UL * 1_073_741_824, hasDiscreteGpu: true));
        Assert.Equal(RebarState.Disabled, HardwareTuningMonitor.EvaluateRebarFromBarSize(256UL * 1_048_576, hasDiscreteGpu: true));
        Assert.Equal(RebarState.Unknown, HardwareTuningMonitor.EvaluateRebarFromBarSize(256UL * 1_048_576, hasDiscreteGpu: false));
        Assert.Equal(RebarState.Unknown, HardwareTuningMonitor.EvaluateRebarFromBarSize(null, hasDiscreteGpu: true));
    }

    [Fact]
    public void SystemHealthMonitor_EvaluatesLowDiskAndHighGpuTempThresholds()
    {
        const long gb = 1_073_741_824L;
        var healthy = SystemHealthMonitor.Evaluate([
            new DriveSpaceReading(@"C:\", 500 * gb, 150 * gb, IsSystemDrive: true),
            new DriveSpaceReading(@"D:\", 1000 * gb, 400 * gb, IsSystemDrive: false)
        ], gpuTempC: 68);
        Assert.False(healthy.HasWarning);
        Assert.False(healthy.HasLowDisk);
        Assert.Equal(GpuThermalState.Normal, healthy.ThermalState);

        var lowDiskAndHot = SystemHealthMonitor.Evaluate([
            new DriveSpaceReading(@"C:\", 500 * gb, 35 * gb, IsSystemDrive: true), // 7% free
            new DriveSpaceReading(@"D:\", 2000 * gb, 18 * gb, IsSystemDrive: false) // < 20 GB
        ], gpuTempC: 85);
        Assert.True(lowDiskAndHot.HasWarning);
        Assert.True(lowDiskAndHot.HasLowDisk);
        Assert.True(lowDiskAndHot.HasHighGpuTemp);
        Assert.All(lowDiskAndHot.Drives, d => Assert.True(d.IsLowSpace));

        var noGpuTemp = SystemHealthMonitor.Evaluate([
            new DriveSpaceReading(@"C:\", 500 * gb, 200 * gb, IsSystemDrive: true)
        ], gpuTempC: null);
        Assert.Equal(GpuThermalState.Unknown, noGpuTemp.ThermalState);
        Assert.False(noGpuTemp.HasWarning);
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
