using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WinPulseOptimizer;

internal enum OverlayFeatureState
{
    Unknown,
    Enabled,
    Disabled
}

internal enum NotificationState
{
    Unknown,
    Allowed,
    Suppressed
}

internal sealed record GamingOverlayStatus(
    OverlayFeatureState GameBarOverlay,
    NotificationState Notifications)
{
    internal bool HasPopupRisk => Notifications == NotificationState.Allowed;
    internal bool HasOverlayOverhead => GameBarOverlay == OverlayFeatureState.Enabled;
}

internal static class GamingOverlayMonitor
{
    private const string GameBarKey = @"Software\Microsoft\GameBar";
    private const string PushNotifKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\PushNotifications";
    private const string NotifSettingsKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Notifications\Settings";

    // QUERY_USER_NOTIFICATION_STATE values
    private const int QunsBusy = 2;
    private const int QunsRunningD3dFullScreen = 3;
    private const int QunsPresentationMode = 4;
    private const int QunsAcceptsNotifications = 5;
    private const int QunsQuietTime = 6;

    internal static GamingOverlayStatus Evaluate(
        int? regUseNexusForGameBar,
        int? regShowStartupPanel,
        int? regToastEnabled,
        int? regGlobalToastsEnabled,
        int? qunsState)
    {
        // On Windows, Game Bar overlay is enabled by default unless UseNexusForGameBarEnabled == 0
        OverlayFeatureState gameBar;
        if (regUseNexusForGameBar == 0)
            gameBar = OverlayFeatureState.Disabled;
        else if (regUseNexusForGameBar == 1 || regShowStartupPanel == 1)
            gameBar = OverlayFeatureState.Enabled;
        else
            gameBar = OverlayFeatureState.Unknown;

        // Toast notifications: suppressed if global toast flag is 0 or OS reports busy/DND/quiet time/presentation
        NotificationState notifications;
        if (regToastEnabled == 0 || regGlobalToastsEnabled == 0 ||
            qunsState is QunsBusy or QunsRunningD3dFullScreen or QunsPresentationMode or QunsQuietTime)
        {
            notifications = NotificationState.Suppressed;
        }
        else if (regToastEnabled == 1 || regGlobalToastsEnabled == 1 || qunsState == QunsAcceptsNotifications)
        {
            notifications = NotificationState.Allowed;
        }
        else
        {
            notifications = NotificationState.Unknown;
        }

        return new(gameBar, notifications);
    }

    internal static GamingOverlayStatus ReadCurrent()
    {
        int? useNexus = ReadHkcuDword(GameBarKey, "UseNexusForGameBarEnabled");
        int? startupPanel = ReadHkcuDword(GameBarKey, "ShowStartupPanel");
        int? toastEnabled = ReadHkcuDword(PushNotifKey, "ToastEnabled");
        int? globalToasts = ReadHkcuDword(NotifSettingsKey, "NOC_GLOBAL_SETTING_TOASTS_ENABLED");

        int? quns = null;
        try
        {
            if (SHQueryUserNotificationState(out int state) == 0)
                quns = state;
        }
        catch { }

        return Evaluate(useNexus, startupPanel, toastEnabled, globalToasts, quns);
    }

    private static int? ReadHkcuDword(string subKey, string valueName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: false);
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

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);
}
