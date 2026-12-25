using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace WinPulseOptimizer;

public partial class InstalledGamesWindow : Window
{
    private sealed class SelectableGame(InstalledGameEntry entry) : INotifyPropertyChanged
    {
        private bool _isSelected;
        public InstalledGameEntry Entry { get; } = entry;
        public string Name => Entry.Name;
        public string Source => Entry.Source;
        public string FileName => Entry.FileName;
        public string ExecutablePath => Entry.ExecutablePath;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly List<SelectableGame> _allGames;
    private List<SelectableGame> _visibleGames;

    internal IReadOnlyList<InstalledGameEntry> SelectedGames { get; private set; } = [];

    internal InstalledGamesWindow(IReadOnlyList<InstalledGameEntry> games)
    {
        InitializeComponent();
        _allGames = games.Select(game => new SelectableGame(game)).ToList();
        _visibleGames = _allGames.ToList();
        ApplyFilter();
        TxtSearch.Focus();
    }

    private void TxtSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        ApplyFilter();

    private void ApplyFilter()
    {
        string query = TxtSearch?.Text.Trim() ?? "";
        _visibleGames = string.IsNullOrEmpty(query)
            ? _allGames.ToList()
            : _allGames.Where(game =>
                game.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                game.Source.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                game.FileName.Contains(query, StringComparison.OrdinalIgnoreCase))
              .ToList();
        LstGames.ItemsSource = _visibleGames;
        TxtEmpty.Visibility = _visibleGames.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSummary();
    }

    private void BtnSelectVisible_Click(object sender, RoutedEventArgs e)
    {
        foreach (var game in _visibleGames) game.IsSelected = true;
        UpdateSummary();
    }

    private void BtnSelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var game in _allGames) game.IsSelected = false;
        UpdateSummary();
    }

    private void ItemSelection_Changed(object sender, RoutedEventArgs e) => UpdateSummary();

    private void UpdateSummary()
    {
        int selected = _allGames.Count(g => g.IsSelected);
        BtnConfirm.IsEnabled = selected > 0;
        TxtSummary.Text = selected == 0
            ? $"{_allGames.Count} juego(s) detectado(s). Marca uno o más para añadir."
            : $"{selected} seleccionado(s) de {_allGames.Count} juego(s) detectado(s).";
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        SelectedGames = _allGames.Where(g => g.IsSelected).Select(g => g.Entry).ToList();
        if (SelectedGames.Count == 0) return;
        DialogResult = true;
    }
}
