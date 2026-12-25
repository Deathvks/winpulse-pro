using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WinPulseOptimizer;

public partial class MainWindow
{
    private CoreIsolationStatus? _coreIsolationStatus;

    private async Task RefreshCoreIsolationAsync()
    {
        if (TxtCoreIsolationSummary == null) return;
        if (BtnRefreshCoreIsolation != null) BtnRefreshCoreIsolation.IsEnabled = false;
        try
        {
            _coreIsolationStatus = await Task.Run(CoreIsolationMonitor.ReadCurrent);
            RenderCoreIsolationStatus();
        }
        catch
        {
            _coreIsolationStatus = new CoreIsolationStatus(IsolationFeatureState.Unknown, IsolationFeatureState.Unknown);
            RenderCoreIsolationStatus();
        }
        finally
        {
            if (BtnRefreshCoreIsolation != null) BtnRefreshCoreIsolation.IsEnabled = true;
        }
    }

    private void RenderCoreIsolationStatus()
    {
        if (TxtCoreIsolationSummary == null || TxtCoreIsolationAdvice == null || TxtCoreIsolationBadge == null) return;
        var status = _coreIsolationStatus;
        if (status == null)
        {
            TxtCoreIsolationBadge.Text = LocalizationManager.Get("Str_Querying", "Consultando…");
            TxtCoreIsolationBadge.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return;
        }

        string FormatState(IsolationFeatureState state) => state switch
        {
            IsolationFeatureState.Running => LocalizationManager.Get("Str_CoreIsoStateRunning", "Activo"),
            IsolationFeatureState.EnabledPendingReboot => LocalizationManager.Get("Str_CoreIsoStatePending", "Activado (reinicio pendiente)"),
            IsolationFeatureState.Off => LocalizationManager.Get("Str_CoreIsoStateOff", "Desactivado"),
            _ => LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible")
        };

        TxtCoreIsolationSummary.Text = string.Format(
            LocalizationManager.Get("Str_CoreIsoSummaryFormat", "VBS: {0}  ·  Integridad de memoria (HVCI): {1}"),
            FormatState(status.Vbs),
            FormatState(status.MemoryIntegrity));

        if (status.HasPerformanceImpact)
        {
            TxtCoreIsolationBadge.Text = LocalizationManager.Get("Str_CoreIsoBadgeWarn", "Posible impacto en FPS");
            TxtCoreIsolationBadge.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            TxtCoreIsolationAdvice.Text = LocalizationManager.Get("Str_CoreIsoAdviceRunning",
                "Puede reducir el rendimiento entre un 5 % y un 15 % en juegos exigentes de CPU. WinPulse no lo desactiva automáticamente porque reduce la seguridad de Windows y algunos anti-cheat o políticas pueden exigirlo. Si quieres cambiarlo, hazlo manualmente en Seguridad de Windows.");
        }
        else if (status.PendingReboot)
        {
            TxtCoreIsolationBadge.Text = LocalizationManager.Get("Str_CoreIsoBadgePending", "Reinicio pendiente");
            TxtCoreIsolationBadge.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            TxtCoreIsolationAdvice.Text = LocalizationManager.Get("Str_CoreIsoAdvicePending",
                "VBS o Integridad de memoria están marcados como activos en el registro y pueden entrar en vigor tras reiniciar Windows. Puedes revisarlo en Seguridad de Windows.");
        }
        else if (status.Vbs == IsolationFeatureState.Off && status.MemoryIntegrity == IsolationFeatureState.Off)
        {
            TxtCoreIsolationBadge.Text = LocalizationManager.Get("Str_CoreIsoBadgeOk", "Sin sobrecarga VBS");
            TxtCoreIsolationBadge.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            TxtCoreIsolationAdvice.Text = LocalizationManager.Get("Str_CoreIsoAdviceOff",
                "VBS e Integridad de memoria están desactivados, por lo que no restan rendimiento en juegos CPU-bound. Ten en cuenta que mantenerlos desactivados reduce esa capa de protección del sistema.");
        }
        else
        {
            TxtCoreIsolationBadge.Text = LocalizationManager.Get("Str_CoreIsoBadgeUnknown", "Solo lectura");
            TxtCoreIsolationBadge.SetResourceReference(TextBlock.ForegroundProperty, "QuietBrush");
            TxtCoreIsolationAdvice.Text = LocalizationManager.Get("Str_CoreIsoAdviceUnknown",
                "No se pudo determinar completamente el estado de VBS/HVCI en este equipo. Puedes comprobarlo manualmente en Seguridad de Windows.");
        }
    }

    private async void BtnRefreshCoreIsolation_Click(object sender, RoutedEventArgs e) =>
        await RefreshCoreIsolationAsync();

    private void BtnOpenCoreIsolation_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("windowsdefender://coreisolation")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log($"No se pudo abrir Seguridad de Windows (Aislamiento del núcleo). {ex.Message}");
        }
    }
}
