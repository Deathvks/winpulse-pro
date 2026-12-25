using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace WinPulseOptimizer;

internal enum RebarState
{
    Unknown,
    Enabled,
    Disabled
}

internal sealed record RamModuleReading(
    ulong CapacityBytes,
    int SmbiosType,
    int RatedSpeedMt,
    int ConfiguredSpeedMt);

internal sealed record RamProfileStatus(
    int ModuleCount,
    double TotalGb,
    string Generation,
    int ActualSpeedMt,
    int RatedSpeedMt,
    bool PossibleDefaultProfile);

internal sealed record HardwareTuningStatus(
    RamProfileStatus Ram,
    RebarState Rebar,
    string? RebarDetail)
{
    internal bool HasAdvisory => Ram.PossibleDefaultProfile || Rebar == RebarState.Disabled;
}

internal static class HardwareTuningMonitor
{
    private const ulong ThresholdRebarBytes = 512UL * 1024 * 1024; // > 512 MB implies large BAR (ReBAR/SAM active)

    internal static RamProfileStatus EvaluateRam(IReadOnlyList<RamModuleReading> modules)
    {
        if (modules.Count == 0)
            return new(0, 0, "", 0, 0, false);

        double totalGb = Math.Round(modules.Sum(m => m.CapacityBytes / 1_073_741_824.0), 1);
        int smbios = modules.FirstOrDefault(m => m.SmbiosType > 0)?.SmbiosType ?? 0;
        string gen = smbios switch
        {
            34 => "DDR5",
            26 => "DDR4",
            24 => "DDR3",
            _ => ""
        };

        var configured = modules.Where(m => m.ConfiguredSpeedMt > 0).Select(m => m.ConfiguredSpeedMt).ToArray();
        var rated = modules.Where(m => m.RatedSpeedMt > 0).Select(m => m.RatedSpeedMt).ToArray();
        int actualMt = configured.Length > 0 ? configured.Min() : (rated.Length > 0 ? rated.Min() : 0);
        int ratedMt = rated.Length > 0 ? rated.Max() : actualMt;

        bool possibleDefault = false;
        if (actualMt > 0)
        {
            if (ratedMt > actualMt && ratedMt - actualMt >= 200)
                possibleDefault = true;
            else if (gen == "DDR4" && actualMt <= 2133)
                possibleDefault = true;
            else if (gen == "DDR5" && actualMt <= 4800)
                possibleDefault = true;
        }

        return new(modules.Count, totalGb, gen, actualMt, ratedMt, possibleDefault);
    }

    internal static RebarState EvaluateRebarFromBarSize(ulong? largestGpuMemoryRangeBytes, bool hasDiscreteGpu)
    {
        if (!hasDiscreteGpu || !largestGpuMemoryRangeBytes.HasValue || largestGpuMemoryRangeBytes.Value == 0)
            return RebarState.Unknown;

        if (largestGpuMemoryRangeBytes.Value >= ThresholdRebarBytes)
            return RebarState.Enabled;

        // Classic 256 MB BAR (268435456 B) or smaller on a discrete GPU strongly indicates ReBAR is disabled
        if (largestGpuMemoryRangeBytes.Value <= 268_435_456UL)
            return RebarState.Disabled;

        return RebarState.Unknown;
    }

    internal static HardwareTuningStatus ReadCurrent()
    {
        var modules = ReadRamModules();
        var ram = EvaluateRam(modules);
        var (rebar, detail) = ReadRebarStatus();
        return new(ram, rebar, detail);
    }

    private static List<RamModuleReading> ReadRamModules()
    {
        var list = new List<RamModuleReading>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Capacity, SMBIOSMemoryType, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory");
            foreach (var obj in searcher.Get().OfType<ManagementObject>())
            {
                using (obj)
                {
                    ulong cap = obj["Capacity"] != null ? Convert.ToUInt64(obj["Capacity"]) : 0;
                    int type = obj["SMBIOSMemoryType"] != null ? Convert.ToInt32(obj["SMBIOSMemoryType"]) : 0;
                    int speed = obj["Speed"] != null ? Convert.ToInt32(obj["Speed"]) : 0;
                    int configured = obj["ConfiguredClockSpeed"] != null ? Convert.ToInt32(obj["ConfiguredClockSpeed"]) : 0;
                    list.Add(new(cap, type, speed, configured));
                }
            }
        }
        catch { }
        return list;
    }

    private static (RebarState State, string? Detail) ReadRebarStatus()
    {
        try
        {
            string? dgpuPnp = null;
            string? dgpuName = null;
            using (var gpuSearcher = new ManagementObjectSearcher(
                "SELECT Name, PNPDeviceID FROM Win32_VideoController"))
            {
                foreach (var obj in gpuSearcher.Get().OfType<ManagementObject>())
                {
                    using (obj)
                    {
                        string name = obj["Name"]?.ToString() ?? "";
                        string pnp = obj["PNPDeviceID"]?.ToString() ?? "";
                        if (string.IsNullOrWhiteSpace(pnp)) continue;

                        bool isDiscreteVendor =
                            name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Arc ", StringComparison.OrdinalIgnoreCase);

                        if (isDiscreteVendor)
                        {
                            dgpuPnp = pnp;
                            dgpuName = name.Trim();
                            break;
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(dgpuPnp))
                return (RebarState.Unknown, null);

            string escapedPnp = dgpuPnp.Replace(@"\", @"\\");
            ulong maxRangeBytes = 0;

            using (var assocSearcher = new ManagementObjectSearcher(
                $"ASSOCIATORS OF {{Win32_PnPEntity.DeviceID='{escapedPnp}'}} WHERE ResultClass=Win32_DeviceMemoryAddress"))
            {
                foreach (var obj in assocSearcher.Get().OfType<ManagementObject>())
                {
                    using (obj)
                    {
                        if (obj["StartingAddress"] == null || obj["EndingAddress"] == null) continue;
                        ulong start = Convert.ToUInt64(obj["StartingAddress"]);
                        ulong end = Convert.ToUInt64(obj["EndingAddress"]);
                        if (end > start)
                        {
                            ulong size = end - start + 1;
                            if (size > maxRangeBytes) maxRangeBytes = size;
                        }
                    }
                }
            }

            var state = EvaluateRebarFromBarSize(maxRangeBytes > 0 ? maxRangeBytes : null, hasDiscreteGpu: true);
            string? detail = maxRangeBytes > 0
                ? $"{dgpuName} · BAR {FormatSize(maxRangeBytes)}"
                : dgpuName;
            return (state, detail);
        }
        catch
        {
            return (RebarState.Unknown, null);
        }
    }

    private static string FormatSize(ulong bytes) =>
        bytes >= 1_073_741_824UL
            ? $"{bytes / 1_073_741_824.0:0.#} GB"
            : $"{bytes / 1_048_576.0:0} MB";
}
