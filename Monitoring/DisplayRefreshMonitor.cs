using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace WinPulseOptimizer;

internal sealed record MonitorRefreshInfo(
    string DisplayName,
    int Width,
    int Height,
    int CurrentHz,
    int MaxHz,
    bool IsPrimary)
{
    internal bool IsBelowMax => MaxHz > 0 && CurrentHz > 0 && MaxHz - CurrentHz >= 5;
}

internal static class DisplayRefreshMonitor
{
    private const int EnumCurrentSettings = -1;
    private const int DisplayDeviceAttachedToDesktop = 0x1;
    private const int DisplayDevicePrimaryDevice = 0x4;

    internal static MonitorRefreshInfo Evaluate(
        string displayName,
        int width,
        int height,
        int currentHz,
        IEnumerable<int> supportedHzAtResolution,
        bool isPrimary = false)
    {
        int maxHz = supportedHzAtResolution
            .Where(hz => hz > 0 && hz <= 1000)
            .DefaultIfEmpty(currentHz > 0 ? currentHz : 0)
            .Max();
        if (currentHz > maxHz) maxHz = currentHz;
        return new(displayName, width, height, currentHz, maxHz, isPrimary);
    }

    internal static MonitorRefreshInfo[] ReadActiveMonitors()
    {
        var results = new List<MonitorRefreshInfo>();
        try
        {
            var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            for (uint devIndex = 0; EnumDisplayDevices(null, devIndex, ref device, 0); devIndex++)
            {
                if ((device.StateFlags & DisplayDeviceAttachedToDesktop) != 0)
                {
                    bool isPrimary = (device.StateFlags & DisplayDevicePrimaryDevice) != 0;
                    var current = NewDevMode();
                    if (EnumDisplaySettings(device.DeviceName, EnumCurrentSettings, ref current))
                    {
                        int width = (int)current.dmPelsWidth;
                        int height = (int)current.dmPelsHeight;
                        int currentHz = (int)current.dmDisplayFrequency;

                        var supported = new List<int>();
                        var mode = NewDevMode();
                        for (int modeIndex = 0; EnumDisplaySettings(device.DeviceName, modeIndex, ref mode); modeIndex++)
                        {
                            if ((int)mode.dmPelsWidth == width && (int)mode.dmPelsHeight == height && mode.dmDisplayFrequency > 0)
                                supported.Add((int)mode.dmDisplayFrequency);
                        }

                        string label = string.IsNullOrWhiteSpace(device.DeviceString)
                            ? device.DeviceName
                            : device.DeviceString.Trim();
                        var info = Evaluate(label, width, height, currentHz, supported, isPrimary);

                        // Include monitor friendly index if multiple identical monitors exist
                        int existingCount = results.Count(r => string.Equals(r.DisplayName, info.DisplayName, StringComparison.OrdinalIgnoreCase));
                        if (existingCount > 0)
                            info = info with { DisplayName = $"{info.DisplayName} ({existingCount + 1})" };

                        results.Add(info);
                    }
                }
                device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            }
        }
        catch { }

        return results.OrderByDescending(m => m.IsPrimary).ToArray();
    }

    private static DEVMODE NewDevMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public int dmDisplayFlags;
        public uint dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);
}
