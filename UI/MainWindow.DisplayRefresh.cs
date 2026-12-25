using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WinPulseOptimizer;

public partial class MainWindow
{
    private MonitorRefreshInfo[]? _displayRefreshInfo;

    private async Task RefreshDisplayRefreshAsync()
    {
        if (TxtDisplayRefreshSummary == null) return;
        if (BtnRefreshDisplayHz != null) BtnRefreshDisplayHz.IsEnabled = false;
        try
        {
            _displayRefreshInfo = await Task.Run(DisplayRefreshMonitor.ReadActiveMonitors);
            RenderDisplayRefreshStatus();
        }
        catch
        {
            _displayRefreshInfo = Array.Empty<MonitorRefreshInfo>();
            RenderDisplayRefreshStatus();
        }
        finally
        {
            if (BtnRefreshDisplayHz != null) BtnRefreshDisplayHz.IsEnabled = true;
        }
    }

    private void RenderDisplayRefreshStatus()
    {
        if (TxtDisplayRefreshSummary == null || TxtDisplayRefreshAdvice == null || TxtDisplayRefreshBadge == null) return;
        var monitors = _displayRefreshInfo;
        if (monitors == null)
        {
            TxtDisplayRefreshBadge.Text = LocalizationManager.Get("Str_Querying", "Consultando…");
            TxtDisplayRefreshBadge.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return;
        }

        if (monitors.Length == 0)
        {
            TxtDisplayRefreshBadge.Text = LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible");
            TxtDisplayRefreshBadge.SetResourceReference(TextBlock.ForegroundProperty, "QuietBrush");
            TxtDisplayRefreshSummary.Text = LocalizationManager.Get("Str_DisplayHzNone", "No se pudieron leer monitores activos.");
            TxtDisplayRefreshAdvice.Text = "";
            return;
        }

        string primaryTag = LocalizationManager.Get("Str_DisplayPrimaryTag", "principal");
        TxtDisplayRefreshSummary.Text = string.Join(Environment.NewLine, monitors.Select(m =>
        {
            string tag = m.IsPrimary ? $" ({primaryTag})" : "";
            return m.IsBelowMax
                ? $"{m.DisplayName}{tag}: {m.Width}×{m.Height} · {m.CurrentHz} Hz / máx. {m.MaxHz} Hz"
                : $"{m.DisplayName}{tag}: {m.Width}×{m.Height} · {m.CurrentHz} Hz";
        }));

        if (monitors.Any(m => m.IsBelowMax))
        {
            TxtDisplayRefreshBadge.Text = LocalizationManager.Get("Str_DisplayHzBadgeWarn", "Hz por debajo del máximo");
            TxtDisplayRefreshBadge.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            TxtDisplayRefreshAdvice.Text = LocalizationManager.Get("Str_DisplayHzAdviceLow",
                "Al menos una pantalla está funcionando por debajo de su tasa de refresco máxima para su resolución actual. Subir los Hz no cambia los FPS, pero mejora muchísimo la fluidez real.");
        }
        else
        {
            TxtDisplayRefreshBadge.Text = LocalizationManager.Get("Str_DisplayHzBadgeOk", "Hz al máximo");
            TxtDisplayRefreshBadge.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            TxtDisplayRefreshAdvice.Text = LocalizationManager.Get("Str_DisplayHzAdviceOk",
                "Todas tus pantallas activas están configuradas a su tasa de refresco máxima para la resolución actual.");
        }
    }

    private async void BtnRefreshDisplayHz_Click(object sender, RoutedEventArgs e) =>
        await RefreshDisplayRefreshAsync();

    private void BtnOpenDisplaySettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("ms-settings:display")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log($"No se pudo abrir la configuración de pantalla. {ex.Message}");
        }
    }
}
