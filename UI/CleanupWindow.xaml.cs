using System.Windows;
using System.Windows.Controls;

namespace WinPulseOptimizer;

public partial class CleanupWindow : Window
{
    public CleanupOptions SelectedOptions { get; private set; } = CleanupOptions.SafeDefault;

    public CleanupWindow()
    {
        InitializeComponent();
        ApplyOptions(CleanupOptions.SafeDefault);
    }

    private void ApplyOptions(CleanupOptions options)
    {
        ChkUserTemp.IsChecked = options.HasFlag(CleanupOptions.UserTemp);
        ChkWindowsTemp.IsChecked = options.HasFlag(CleanupOptions.WindowsTemp);
        ChkDnsCache.IsChecked = options.HasFlag(CleanupOptions.DnsCache);
        ChkRecycleBin.IsChecked = options.HasFlag(CleanupOptions.RecycleBin);
        ChkShaderCaches.IsChecked = options.HasFlag(CleanupOptions.ShaderCaches);
        ChkTrimRam.IsChecked = options.HasFlag(CleanupOptions.TrimRam);
        UpdateSummary();
    }

    private CleanupOptions ReadOptions()
    {
        CleanupOptions options = CleanupOptions.None;
        if (ChkUserTemp?.IsChecked == true) options |= CleanupOptions.UserTemp;
        if (ChkWindowsTemp?.IsChecked == true) options |= CleanupOptions.WindowsTemp;
        if (ChkDnsCache?.IsChecked == true) options |= CleanupOptions.DnsCache;
        if (ChkRecycleBin?.IsChecked == true) options |= CleanupOptions.RecycleBin;
        if (ChkShaderCaches?.IsChecked == true) options |= CleanupOptions.ShaderCaches;
        if (ChkTrimRam?.IsChecked == true) options |= CleanupOptions.TrimRam;
        return options;
    }

    private void Option_Changed(object sender, RoutedEventArgs e) => UpdateSummary();

    private void BtnPresetSafe_Click(object sender, RoutedEventArgs e) =>
        ApplyOptions(CleanupOptions.SafeDefault);

    private void BtnPresetNoAdmin_Click(object sender, RoutedEventArgs e) =>
        ApplyOptions(CleanupOptions.UserTemp | CleanupOptions.DnsCache);

    private void BtnPresetAll_Click(object sender, RoutedEventArgs e) =>
        ApplyOptions(CleanupOptions.UserTemp | CleanupOptions.WindowsTemp | CleanupOptions.DnsCache |
                     CleanupOptions.RecycleBin | CleanupOptions.ShaderCaches | CleanupOptions.TrimRam);

    private void UpdateSummary()
    {
        if (TxtCleanupSummary == null || BtnConfirmCleanup == null) return;
        var options = ReadOptions();
        int count = 0;
        if (options.HasFlag(CleanupOptions.UserTemp)) count++;
        if (options.HasFlag(CleanupOptions.WindowsTemp)) count++;
        if (options.HasFlag(CleanupOptions.DnsCache)) count++;
        if (options.HasFlag(CleanupOptions.RecycleBin)) count++;
        if (options.HasFlag(CleanupOptions.ShaderCaches)) count++;
        if (options.HasFlag(CleanupOptions.TrimRam)) count++;

        BtnConfirmCleanup.IsEnabled = count > 0;
        if (count == 0)
        {
            TxtCleanupSummary.Text = "Marca al menos una opción para limpiar.";
            TxtCleanupSummary.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        }
        else if (options.HasFlag(CleanupOptions.ShaderCaches))
        {
            TxtCleanupSummary.Text = $"{count} opción(es) · Incluye cachés de shaders GPU.";
            TxtCleanupSummary.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
        }
        else
        {
            TxtCleanupSummary.Text = $"{count} opción(es) · Cachés de shaders protegidas.";
            TxtCleanupSummary.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        }
    }

    private void BtnConfirmCleanup_Click(object sender, RoutedEventArgs e)
    {
        SelectedOptions = ReadOptions();
        if (SelectedOptions == CleanupOptions.None) return;
        DialogResult = true;
    }
}
