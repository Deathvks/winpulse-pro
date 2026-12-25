using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WinPulseOptimizer;

public partial class MainWindow
{
    private GamingOverlayStatus? _gamingOverlayStatus;

    private async Task RefreshGamingOverlayAsync()
    {
        if (TxtGamingOverlaySummary == null) return;
        if (BtnRefreshGamingOverlay != null) BtnRefreshGamingOverlay.IsEnabled = false;
        try
        {
            _gamingOverlayStatus = await Task.Run(GamingOverlayMonitor.ReadCurrent);
            RenderGamingOverlayStatus();
        }
        catch
        {
            _gamingOverlayStatus = new GamingOverlayStatus(OverlayFeatureState.Unknown, NotificationState.Unknown);
            RenderGamingOverlayStatus();
        }
        finally
        {
            if (BtnRefreshGamingOverlay != null) BtnRefreshGamingOverlay.IsEnabled = true;
        }
    }

    private void RenderGamingOverlayStatus()
    {
        if (TxtGamingOverlaySummary == null || TxtGamingOverlayAdvice == null || TxtGamingOverlayBadge == null) return;
        var status = _gamingOverlayStatus;
        if (status == null)
        {
            TxtGamingOverlayBadge.Text = LocalizationManager.Get("Str_Querying", "Consultando…");
            TxtGamingOverlayBadge.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return;
        }

        string gameBarText = status.GameBarOverlay switch
        {
            OverlayFeatureState.Enabled => LocalizationManager.Get("Str_OverlayStateEnabled", "Activo"),
            OverlayFeatureState.Disabled => LocalizationManager.Get("Str_OverlayStateDisabled", "Desactivado"),
            _ => LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible")
        };

        string notifText = status.Notifications switch
        {
            NotificationState.Suppressed => LocalizationManager.Get("Str_NotifStateSuppressed", "Silenciadas / No molestar"),
            NotificationState.Allowed => LocalizationManager.Get("Str_NotifStateAllowed", "Activas"),
            _ => LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible")
        };

        TxtGamingOverlaySummary.Text = string.Format(
            LocalizationManager.Get("Str_OverlaySummaryFormat", "Xbox Game Bar: {0}  ·  Notificaciones: {1}"),
            gameBarText,
            notifText);

        if (status.HasPopupRisk || status.HasOverlayOverhead)
        {
            TxtGamingOverlayBadge.Text = LocalizationManager.Get("Str_OverlayBadgeWarn", "Revisar antes de jugar");
            TxtGamingOverlayBadge.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            TxtGamingOverlayAdvice.Text = LocalizationManager.Get("Str_OverlayAdviceWarn",
                "Con Xbox Game Bar activo o notificaciones sin silenciar pueden aparecer pop-ups o superposiciones que causan micro-tirones al jugar. Activa No molestar o desactiva el acceso rápido desde Configuración de Windows.");
        }
        else if (status.GameBarOverlay == OverlayFeatureState.Disabled && status.Notifications == NotificationState.Suppressed)
        {
            TxtGamingOverlayBadge.Text = LocalizationManager.Get("Str_OverlayBadgeOk", "Sin pop-ups ni overlay");
            TxtGamingOverlayBadge.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            TxtGamingOverlayAdvice.Text = LocalizationManager.Get("Str_OverlayAdviceOk",
                "Xbox Game Bar está desactivado y las notificaciones están silenciadas: no interrumpirán ni añadirán sobrecarga en tus sesiones.");
        }
        else
        {
            TxtGamingOverlayBadge.Text = LocalizationManager.Get("Str_CoreIsoBadgeUnknown", "Solo lectura");
            TxtGamingOverlayBadge.SetResourceReference(TextBlock.ForegroundProperty, "QuietBrush");
            TxtGamingOverlayAdvice.Text = LocalizationManager.Get("Str_OverlayAdviceNeutral",
                "Puedes comprobar Xbox Game Bar y el modo No molestar directamente en Configuración de Windows.");
        }
    }

    private async void BtnRefreshGamingOverlay_Click(object sender, RoutedEventArgs e) =>
        await RefreshGamingOverlayAsync();

    private void BtnOpenGameBarSettings_Click(object sender, RoutedEventArgs e) =>
        OpenWindowsSettingsUri("ms-settings:gaming-gamebar", "Xbox Game Bar");

    private void BtnOpenNotificationSettings_Click(object sender, RoutedEventArgs e) =>
        OpenWindowsSettingsUri("ms-settings:notifications", "Notificaciones");

    private void OpenWindowsSettingsUri(string uri, string label)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log($"No se pudo abrir {label} en Configuración de Windows. {ex.Message}");
        }
    }
}
