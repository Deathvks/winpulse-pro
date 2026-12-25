using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WinPulseOptimizer;

public partial class MainWindow
{
    private HardwareTuningStatus? _hardwareTuningStatus;

    private async Task RefreshHardwareTuningAsync()
    {
        if (TxtHardwareTuningSummary == null) return;
        if (BtnRefreshHardwareTuning != null) BtnRefreshHardwareTuning.IsEnabled = false;
        try
        {
            _hardwareTuningStatus = await Task.Run(HardwareTuningMonitor.ReadCurrent);
            RenderHardwareTuningStatus();
        }
        catch
        {
            _hardwareTuningStatus = new HardwareTuningStatus(new(0, 0, "", 0, 0, false), RebarState.Unknown, null);
            RenderHardwareTuningStatus();
        }
        finally
        {
            if (BtnRefreshHardwareTuning != null) BtnRefreshHardwareTuning.IsEnabled = true;
        }
    }

    private void RenderHardwareTuningStatus()
    {
        if (TxtHardwareTuningSummary == null || TxtHardwareTuningAdvice == null || TxtHardwareTuningBadge == null) return;
        var status = _hardwareTuningStatus;
        if (status == null)
        {
            TxtHardwareTuningBadge.Text = LocalizationManager.Get("Str_Querying", "Consultando…");
            TxtHardwareTuningBadge.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return;
        }

        string ramText;
        if (status.Ram.ModuleCount == 0 || status.Ram.ActualSpeedMt <= 0)
        {
            ramText = LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible");
        }
        else
        {
            string gen = string.IsNullOrWhiteSpace(status.Ram.Generation) ? "" : $"{status.Ram.Generation} ";
            string rated = status.Ram.RatedSpeedMt > status.Ram.ActualSpeedMt
                ? $" (rated {status.Ram.RatedSpeedMt} MT/s)"
                : "";
            ramText = $"{status.Ram.TotalGb:0.#} GB {gen}· {status.Ram.ActualSpeedMt} MT/s{rated} ({status.Ram.ModuleCount}x)";
        }

        string rebarText = status.Rebar switch
        {
            RebarState.Enabled => LocalizationManager.Get("Str_RebarOn", "Activo"),
            RebarState.Disabled => LocalizationManager.Get("Str_RebarOff", "Posiblemente desactivado (BAR ≤ 256 MB)"),
            _ => LocalizationManager.Get("Str_CoreIsoStateUnknown", "No disponible")
        };
        if (!string.IsNullOrWhiteSpace(status.RebarDetail))
            rebarText = $"{rebarText} · {status.RebarDetail}";

        TxtHardwareTuningSummary.Text = string.Format(
            LocalizationManager.Get("Str_HwTuneSummaryFormat", "RAM: {0}{1}ReBAR / SAM: {2}"),
            ramText,
            Environment.NewLine,
            rebarText);

        if (status.HasAdvisory)
        {
            TxtHardwareTuningBadge.Text = LocalizationManager.Get("Str_HwTuneBadgeWarn", "Revisar en BIOS");
            TxtHardwareTuningBadge.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");

            string ramHint = status.Ram.PossibleDefaultProfile
                ? LocalizationManager.Get("Str_HwTuneRamHint", "Tu RAM parece estar en velocidad base JEDEC (p. ej. 2133/4800 MT/s) o por debajo de su perfil nominal; activa XMP/EXPO en la BIOS si tus módulos lo admiten.")
                : "";
            string rebarHint = status.Rebar == RebarState.Disabled
                ? LocalizationManager.Get("Str_HwTuneRebarHint", "Tu gráfica dedicada muestra un BAR de ≤ 256 MB (ReBAR/SAM suele estar desactivado en BIOS). Activarlo puede mejorar FPS y 1 % low en juegos modernos.")
                : "";
            TxtHardwareTuningAdvice.Text = string.Join(" ", new[] { ramHint, rebarHint }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }
        else if (status.Ram.ModuleCount > 0 && status.Rebar == RebarState.Enabled)
        {
            TxtHardwareTuningBadge.Text = LocalizationManager.Get("Str_HwTuneBadgeOk", "Perfil óptimo");
            TxtHardwareTuningBadge.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            TxtHardwareTuningAdvice.Text = LocalizationManager.Get("Str_HwTuneAdviceOk",
                "La RAM no parece limitada a velocidad base JEDEC y Resizable BAR está activo en tu gráfica dedicada.");
        }
        else
        {
            TxtHardwareTuningBadge.Text = LocalizationManager.Get("Str_CoreIsoBadgeUnknown", "Solo lectura");
            TxtHardwareTuningBadge.SetResourceReference(TextBlock.ForegroundProperty, "QuietBrush");
            TxtHardwareTuningAdvice.Text = LocalizationManager.Get("Str_HwTuneAdviceNeutral",
                "Diagnóstico informativo de BIOS. Puedes verificar XMP/EXPO y Resizable BAR (o SmartAccess Memory) en la BIOS o en el panel de tu gráfica.");
        }
    }

    private async void BtnRefreshHardwareTuning_Click(object sender, RoutedEventArgs e) =>
        await RefreshHardwareTuningAsync();
}
