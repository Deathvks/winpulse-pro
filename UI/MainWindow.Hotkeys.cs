using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using WinForms = System.Windows.Forms;

namespace WinPulseOptimizer;

public partial class MainWindow
{
    private GlobalHotkeys? _globalHotkeys;
    private HwndSource? _hotkeyHwndSource;
    private bool _globalHotkeysEnabled;
    private Dictionary<string, string> _hotkeyOverrides = new(StringComparer.OrdinalIgnoreCase);
    private GlobalHotkeyBinding[] _activeHotkeyBindings = GlobalHotkeys.Bindings;

    private void LoadGlobalHotkeysSettings(AuditStore store)
    {
        _globalHotkeysEnabled = store.GlobalHotkeysEnabled;
        _hotkeyOverrides = store.GlobalHotkeys != null
            ? new Dictionary<string, string>(store.GlobalHotkeys, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _activeHotkeyBindings = GlobalHotkeys.BuildBindings(_hotkeyOverrides);
        SwGlobalHotkeys.IsChecked = _globalHotkeysEnabled;
        UpdateHotkeyEditorBoxes();
        ApplyGlobalHotkeysState(_globalHotkeysEnabled, logResult: false);
    }

    private void UpdateHotkeyEditorBoxes()
    {
        foreach (var binding in _activeHotkeyBindings)
        {
            TextBox? box = binding.Action switch
            {
                GlobalHotkeyAction.ToggleGameStudy => TxtHotkeyGameStudy,
                GlobalHotkeyAction.AutoCloseBackground => TxtHotkeyAutoClose,
                GlobalHotkeyAction.ToggleWindow => TxtHotkeyToggleWindow,
                _ => null
            };
            if (box != null) box.Text = binding.DisplayChord;
        }
    }

    private void RefreshHotkeysLocalization()
    {
        if (TxtGlobalHotkeysStatus == null) return;
        ApplyGlobalHotkeysStatusText(null);
    }

    private void SwGlobalHotkeys_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool enable = SwGlobalHotkeys.IsChecked == true;
        var store = HistoryManager.Load();
        store.GlobalHotkeysEnabled = enable;
        if (!HistoryManager.Save(store))
        {
            SwGlobalHotkeys.IsChecked = _globalHotkeysEnabled;
            TxtGlobalHotkeysStatus.Text = LocalizationManager.Get("Str_HotkeysSaveError", "No se pudo guardar la configuración de atajos.");
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            return;
        }
        _globalHotkeysEnabled = enable;
        ApplyGlobalHotkeysState(enable, logResult: true);
    }

    private void TxtHotkey_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || box.Tag is not string actionName) return;
        if (!Enum.TryParse<GlobalHotkeyAction>(actionName, out var action)) return;

        Key effective = e.Key == Key.System ? e.SystemKey : e.Key;
        if (effective is Key.Tab) return;
        e.Handled = true;

        if (effective == Key.Escape)
        {
            UpdateHotkeyEditorBoxes();
            Keyboard.ClearFocus();
            return;
        }

        if (!GlobalHotkeys.TryFormatWpfEvent(Keyboard.Modifiers, e.Key, e.SystemKey, out string chord))
        {
            TxtGlobalHotkeysStatus.Text = LocalizationManager.Get(
                "Str_HotkeysNeedModifier",
                "Pulsa al menos una tecla modificadora (Ctrl, Alt, Shift o Win) junto con otra tecla.");
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            return;
        }

        SaveCustomHotkey(action, chord);
        Keyboard.ClearFocus();
    }

    private void BtnResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        _hotkeyOverrides.Clear();
        _activeHotkeyBindings = GlobalHotkeys.BuildBindings(_hotkeyOverrides);
        UpdateHotkeyEditorBoxes();

        var store = HistoryManager.Load();
        store.GlobalHotkeys = null;
        if (!HistoryManager.Save(store))
        {
            TxtGlobalHotkeysStatus.Text = LocalizationManager.Get("Str_HotkeysSaveError", "No se pudo guardar la configuración de atajos.");
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            return;
        }

        ApplyGlobalHotkeysState(_globalHotkeysEnabled, logResult: true);
    }

    private void SaveCustomHotkey(GlobalHotkeyAction action, string chord)
    {
        var candidate = new Dictionary<string, string>(_hotkeyOverrides, StringComparer.OrdinalIgnoreCase)
        {
            [action.ToString()] = chord
        };
        var candidateBindings = GlobalHotkeys.BuildBindings(candidate);
        var duplicates = GlobalHotkeys.FindDuplicateChords(candidateBindings);
        if (duplicates.Length > 0)
        {
            TxtGlobalHotkeysStatus.Text = string.Format(
                LocalizationManager.Get("Str_HotkeysDuplicate", "Combinación duplicada: {0}. Elige otra tecla."),
                string.Join(", ", duplicates));
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            UpdateHotkeyEditorBoxes();
            return;
        }

        _hotkeyOverrides = candidate;
        _activeHotkeyBindings = candidateBindings;
        UpdateHotkeyEditorBoxes();

        var store = HistoryManager.Load();
        store.GlobalHotkeys = new Dictionary<string, string>(_hotkeyOverrides, StringComparer.OrdinalIgnoreCase);
        if (!HistoryManager.Save(store))
        {
            TxtGlobalHotkeysStatus.Text = LocalizationManager.Get("Str_HotkeysSaveError", "No se pudo guardar la configuración de atajos.");
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            return;
        }

        ApplyGlobalHotkeysState(_globalHotkeysEnabled, logResult: true);
    }

    private IReadOnlyList<GlobalHotkeyBinding> _lastFailedHotkeys = Array.Empty<GlobalHotkeyBinding>();

    private void ApplyGlobalHotkeysState(bool enable, bool logResult)
    {
        _activeHotkeyBindings = GlobalHotkeys.BuildBindings(_hotkeyOverrides);
        if (!enable)
        {
            _globalHotkeys?.UnregisterAll();
            _lastFailedHotkeys = Array.Empty<GlobalHotkeyBinding>();
            ApplyGlobalHotkeysStatusText(_lastFailedHotkeys);
            if (logResult)
                Log(LocalizationManager.Get("Str_HotkeysLogDisabled", "Atajos de teclado globales desactivados."));
            return;
        }

        var helper = new WindowInteropHelper(this);
        IntPtr hwnd = helper.EnsureHandle();
        if (_hotkeyHwndSource == null)
        {
            _hotkeyHwndSource = HwndSource.FromHwnd(hwnd);
            _hotkeyHwndSource?.AddHook(HotkeyWndProc);
        }

        _globalHotkeys ??= new GlobalHotkeys(hwnd);
        var failed = _globalHotkeys.RegisterAll(_activeHotkeyBindings);
        _lastFailedHotkeys = failed;
        ApplyGlobalHotkeysStatusText(failed);

        string summary = string.Join(" · ", _activeHotkeyBindings.Select(b => b.DisplayChord));
        if (failed.Count == 0)
        {
            if (logResult)
                Log(string.Format(LocalizationManager.Get("Str_HotkeysLogEnabled", "Atajos globales activos: {0}."), summary));
        }
        else
        {
            string conflicts = string.Join(", ", failed.Select(b => b.DisplayChord));
            Log(string.Format(LocalizationManager.Get("Str_HotkeysLogConflict", "No se pudieron registrar algunos atajos globales porque otra app los usa: {0}."), conflicts));
        }
    }

    private void ApplyGlobalHotkeysStatusText(IReadOnlyList<GlobalHotkeyBinding>? failed)
    {
        var effectiveFailed = failed ?? _lastFailedHotkeys;
        if (!_globalHotkeysEnabled)
        {
            TxtGlobalHotkeysStatus.Text = LocalizationManager.Get("Str_Disabled", "Desactivado");
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "QuietBrush");
            return;
        }

        if (effectiveFailed.Count == 0)
        {
            string summary = string.Join(" · ", _activeHotkeyBindings.Select(b => b.DisplayChord));
            TxtGlobalHotkeysStatus.Text = string.Format(LocalizationManager.Get("Str_HotkeysActiveFormat", "Activos: {0}"), summary);
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        }
        else
        {
            string conflicts = string.Join(", ", effectiveFailed.Select(b => b.DisplayChord));
            TxtGlobalHotkeysStatus.Text = string.Format(LocalizationManager.Get("Str_HotkeysConflictFormat", "En uso por otra app: {0}"), conflicts);
            TxtGlobalHotkeysStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
        }
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != GlobalHotkeys.WmHotKey || _forceExit) return IntPtr.Zero;
        int id = wParam.ToInt32();
        if (!Enum.IsDefined(typeof(GlobalHotkeyAction), id)) return IntPtr.Zero;

        handled = true;
        var action = (GlobalHotkeyAction)id;
        Dispatcher.BeginInvoke(new Action(() => HandleGlobalHotkeyAsync(action)));
        return IntPtr.Zero;
    }

    private async void HandleGlobalHotkeyAsync(GlobalHotkeyAction action)
    {
        if (_forceExit) return;
        switch (action)
        {
            case GlobalHotkeyAction.ToggleWindow:
                if (IsVisible && WindowState != WindowState.Minimized)
                    HideToTray(showBalloon: false);
                else
                    RestoreFromTray();
                break;

            case GlobalHotkeyAction.AutoCloseBackground:
                BtnAutoCloseApps_Click(this, new RoutedEventArgs());
                break;

            case GlobalHotkeyAction.ToggleGameStudy:
                if (_startingUp || _systemChangeInProgress || _benchmarkCancellation != null) return;
                string target = GlobalHotkeys.ResolveToggleProfileTarget(_activeProfileTag);
                string chord = _activeHotkeyBindings
                    .FirstOrDefault(b => b.Action == GlobalHotkeyAction.ToggleGameStudy)?.DisplayChord
                    ?? GlobalHotkeys.GetDefaultChord(GlobalHotkeyAction.ToggleGameStudy);
                bool hidden = !IsVisible || WindowState == WindowState.Minimized;
                if (hidden)
                    _trayIcon?.ShowBalloonTip(3000, "WinPulse Pro",
                        target == "JUGAR"
                            ? LocalizationManager.Get("Str_HotkeyBalloonGame", "Cambiando a Jugar (Máximo)…")
                            : LocalizationManager.Get("Str_HotkeyBalloonStudy", "Cambiando a Estudiar / Trabajar…"),
                        WinForms.ToolTipIcon.Info);

                string fromHotkey = string.Format(
                    LocalizationManager.Get("Str_HotkeyProfileNote", "Activado con atajo global ({0})."), chord);
                if (target == "JUGAR")
                    await ApplyGamingModeAsync(
                        LocalizationManager.Get("Str_HotkeyLogGame", "Atajo: Activaste Jugar"), fromHotkey);
                else
                    await ApplyStudyModeAsync(
                        LocalizationManager.Get("Str_HotkeyLogStudy", "Atajo: Activaste Estudiar / Trabajar"), fromHotkey);
                break;
        }
    }

    private void DisposeGlobalHotkeys()
    {
        _globalHotkeys?.Dispose();
        _globalHotkeys = null;
        if (_hotkeyHwndSource != null)
        {
            _hotkeyHwndSource.RemoveHook(HotkeyWndProc);
            _hotkeyHwndSource = null;
        }
    }
}
