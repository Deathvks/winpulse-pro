using System;
using System.Linq;
using System.Management;
using Microsoft.Win32;

namespace WinPulseOptimizer;

internal enum IsolationFeatureState
{
    Unknown,
    Off,
    EnabledPendingReboot,
    Running
}

internal sealed record CoreIsolationStatus(
    IsolationFeatureState Vbs,
    IsolationFeatureState MemoryIntegrity)
{
    internal bool HasPerformanceImpact =>
        Vbs == IsolationFeatureState.Running || MemoryIntegrity == IsolationFeatureState.Running;

    internal bool PendingReboot =>
        Vbs == IsolationFeatureState.EnabledPendingReboot || MemoryIntegrity == IsolationFeatureState.EnabledPendingReboot;
}

internal static class CoreIsolationMonitor
{
    private const string DeviceGuardKey = @"SYSTEM\CurrentControlSet\Control\DeviceGuard";
    private const string HvciKey = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";
    private const int HvciServiceId = 2;

    internal static CoreIsolationStatus Evaluate(
        int? wmiVbsStatus,
        int[]? wmiRunningServices,
        int? regVbsEnabled,
        int? regHvciEnabled)
    {
        var vbs = wmiVbsStatus switch
        {
            2 => IsolationFeatureState.Running,
            1 => IsolationFeatureState.EnabledPendingReboot,
            0 => regVbsEnabled == 1 ? IsolationFeatureState.EnabledPendingReboot : IsolationFeatureState.Off,
            _ => regVbsEnabled switch
            {
                1 => IsolationFeatureState.EnabledPendingReboot,
                0 => IsolationFeatureState.Off,
                _ => IsolationFeatureState.Unknown
            }
        };

        IsolationFeatureState hvci;
        if (wmiRunningServices != null && wmiRunningServices.Contains(HvciServiceId))
        {
            hvci = IsolationFeatureState.Running;
        }
        else if (regHvciEnabled == 1)
        {
            hvci = IsolationFeatureState.EnabledPendingReboot;
        }
        else if (regHvciEnabled == 0 || wmiVbsStatus is 0 or 2)
        {
            hvci = IsolationFeatureState.Off;
        }
        else
        {
            hvci = IsolationFeatureState.Unknown;
        }

        return new(vbs, hvci);
    }

    internal static CoreIsolationStatus ReadCurrent()
    {
        int? regVbs = ReadDword(DeviceGuardKey, "EnableVirtualizationBasedSecurity");
        int? regHvci = ReadDword(HvciKey, "Enabled");
        int? wmiVbs = null;
        int[]? wmiRunning = null;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\DeviceGuard",
                "SELECT VirtualizationBasedSecurityStatus, SecurityServicesRunning FROM Win32_DeviceGuard");
            foreach (var obj in searcher.Get().OfType<ManagementObject>())
            {
                using (obj)
                {
                    if (obj["VirtualizationBasedSecurityStatus"] is uint status)
                        wmiVbs = (int)status;
                    else if (obj["VirtualizationBasedSecurityStatus"] != null)
                        wmiVbs = Convert.ToInt32(obj["VirtualizationBasedSecurityStatus"]);

                    if (obj["SecurityServicesRunning"] is uint[] services)
                        wmiRunning = services.Select(s => (int)s).ToArray();
                    else if (obj["SecurityServicesRunning"] is Array arr)
                        wmiRunning = arr.Cast<object>().Select(Convert.ToInt32).ToArray();
                    break;
                }
            }
        }
        catch { }

        return Evaluate(wmiVbs, wmiRunning, regVbs, regHvci);
    }

    private static int? ReadDword(string subKey, string valueName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(subKey, writable: false);
            return key?.GetValue(valueName) switch
            {
                int i => i,
                uint u => (int)u,
                _ => null
            };
        }
        catch
        {
            return null;
        }
    }
}
