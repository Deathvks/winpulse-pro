using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinPulseOptimizer;

internal enum GpuThermalState
{
    Unknown,
    Normal,
    High
}

internal sealed record DriveSpaceReading(string Name, long TotalBytes, long FreeBytes, bool IsSystemDrive);

internal sealed record DriveHealthItem(
    string Name,
    double FreeGb,
    double TotalGb,
    double FreePercent,
    bool IsSystemDrive,
    bool IsLowSpace);

internal sealed record SystemHealthStatus(
    DriveHealthItem[] Drives,
    double? GpuTempC,
    GpuThermalState ThermalState)
{
    internal bool HasLowDisk => Drives.Any(d => d.IsLowSpace);
    internal bool HasHighGpuTemp => ThermalState == GpuThermalState.High;
    internal bool HasWarning => HasLowDisk || HasHighGpuTemp;
}

internal static class SystemHealthMonitor
{
    internal const double LowDiskPercentThreshold = 10.0;
    internal const double LowDiskAbsoluteGbThreshold = 20.0;
    internal const double HighGpuTempThresholdC = 83.0;

    internal static SystemHealthStatus Evaluate(IEnumerable<DriveSpaceReading> drives, double? gpuTempC)
    {
        var items = drives
            .Where(d => d.TotalBytes > 0)
            .Select(d =>
            {
                double totalGb = d.TotalBytes / 1_073_741_824.0;
                double freeGb = Math.Max(0, d.FreeBytes) / 1_073_741_824.0;
                double freePct = (freeGb / totalGb) * 100.0;
                bool low = freePct < LowDiskPercentThreshold || (totalGb >= 40.0 && freeGb < LowDiskAbsoluteGbThreshold);
                return new DriveHealthItem(
                    d.Name,
                    Math.Round(freeGb, 1),
                    Math.Round(totalGb, 1),
                    Math.Round(freePct, 1),
                    d.IsSystemDrive,
                    low);
            })
            .OrderByDescending(d => d.IsSystemDrive)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var thermal = gpuTempC switch
        {
            null or <= 0 => GpuThermalState.Unknown,
            >= HighGpuTempThresholdC => GpuThermalState.High,
            _ => GpuThermalState.Normal
        };

        return new(items, gpuTempC is > 0 ? gpuTempC : null, thermal);
    }

    internal static SystemHealthStatus ReadCurrent()
    {
        string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var drives = new List<DriveSpaceReading>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                    bool isSys = string.Equals(drive.Name, sysRoot, StringComparison.OrdinalIgnoreCase);
                    drives.Add(new(drive.Name, drive.TotalSize, drive.AvailableFreeSpace, isSys));
                }
                catch { }
            }
        }
        catch { }

        double? gpuTemp = null;
        try
        {
            gpuTemp = HardwareMonitor.GetNvidiaTelemetry().TempC;
        }
        catch { }

        return Evaluate(drives, gpuTemp);
    }
}
