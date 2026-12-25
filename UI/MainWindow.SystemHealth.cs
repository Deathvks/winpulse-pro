using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WinPulseOptimizer;

public partial class MainWindow
{
    private SystemHealthStatus? _systemHealthStatus;

    private async Task RefreshSystemHealthAsync()
    {
        if (TxtSystemHealthSummary == null) return;
        if (BtnRefreshSystemHealth != null) BtnRefreshSystemHealth.IsEnabled = false;
        try
        {
            _systemHealthStatus = await Task.Run(SystemHealthMonitor.ReadCurrent);
            RenderSystemHealthStatus();
        }
        catch
        {
            _systemHealthStatus = new SystemHealthStatus(Array.Empty<DriveHealthItem>(), null, GpuThermalState.Unknown);
            RenderSystemHealthStatus();
        }
        finally
        {
            if (BtnRefreshSystemHealth != null) BtnRefreshSystemHealth.IsEnabled = true;
        }
    }

    private void RenderSystemHealthStatus()
    {
        if (TxtSystemHealthSummary == null || TxtSystemHealthAdvice == null || TxtSystemHealthBadge == null) return;
        var status = _systemHealthStatus;
        if (status == null)
        {
            TxtSystemHealthBadge.Text = LocalizationManager.Get("Str_Querying", "Consultando…");
            TxtSystemHealthBadge.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return;
        }

        string diskLine = status.Drives.Length == 0
            ? LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible")
            : string.Join("  ·  ", status.Drives.Select(d =>
            {
                string warn = d.IsLowSpace ? " ⚠" : "";
                return $"{d.Name} {d.FreeGb:0.#} GB ({d.FreePercent:0.#}%){warn}";
            }));

        string gpuTempLine = status.GpuTempC.HasValue
            ? $"{status.GpuTempC.Value:0} °C"
            : LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible");

        TxtSystemHealthSummary.Text = string.Format(
            LocalizationManager.Get("Str_SysHealthSummaryFormat", "Espacio libre: {0}{1}Temperatura GPU: {2}"),
            diskLine,
            Environment.NewLine,
            gpuTempLine);

        if (status.HasWarning)
        {
            TxtSystemHealthBadge.Text = LocalizationManager.Get("Str_SysHealthBadgeWarn", "Atención requerida");
            TxtSystemHealthBadge.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");

            string diskHint = status.HasLowDisk
                ? LocalizationManager.Get("Str_SysHealthDiskHint", "Hay al menos un disco por debajo del 10 % libre (o < 20 GB). Los SSD casi llenos pierden velocidad de escritura y alargan las cargas en juegos.")
                : "";
            string tempHint = status.HasHighGpuTemp
                ? LocalizationManager.Get("Str_SysHealthTempHint", "La GPU supera los 83 °C: es posible que esté reduciendo frecuencias por temperatura (throttling). Revisa ventilación, polvo o perfil de ventiladores.")
                : "";
            TxtSystemHealthAdvice.Text = string.Join(" ", new[] { diskHint, tempHint }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }
        else if (status.Drives.Length > 0)
        {
            TxtSystemHealthBadge.Text = LocalizationManager.Get("Str_SysHealthBadgeOk", "En buen estado");
            TxtSystemHealthBadge.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            TxtSystemHealthAdvice.Text = LocalizationManager.Get("Str_SysHealthAdviceOk",
                "Todos los discos fijos tienen espacio suficiente y no se detecta alerta térmica en la GPU.");
        }
        else
        {
            TxtSystemHealthBadge.Text = LocalizationManager.Get("Str_CoreIsoBadgeUnknown", "Solo lectura");
            TxtSystemHealthBadge.SetResourceReference(TextBlock.ForegroundProperty, "QuietBrush");
            TxtSystemHealthAdvice.Text = "";
        }
    }

    private async void BtnRefreshSystemHealth_Click(object sender, RoutedEventArgs e) =>
        await RefreshSystemHealthAsync();

    private void BtnOpenStorageSettings_Click(object sender, RoutedEventArgs e) =>
        OpenWindowsSettingsUri("ms-settings:storagesense", "Almacenamiento");
}
