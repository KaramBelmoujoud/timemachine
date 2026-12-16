using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using TimeMachine.Core;

namespace TimeMachine.App;

public partial class MainWindow : Window
{
    private readonly BrowserViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        _vm.Load();
        Agent.EnsureRunning();

        // Opened from Explorer's "Browse history": start in that folder, with the right-clicked file selected.
        var launch = LaunchArgs.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
        if (launch.Folder is not null && Directory.Exists(launch.Folder)) _vm.Navigate(launch.Folder);
        if (launch.Select is not null && _vm.Rows.FirstOrDefault(r => string.Equals(r.Name, launch.Select, StringComparison.OrdinalIgnoreCase)) is { } row)
        {
            Items.SelectedItem = row;
            Loaded += (_, _) => Items.ScrollIntoView(row);
        }
        if (_vm.ShowWelcome) FillSuggestions(launch.Folder);

        // Pick up saves the background saver made while the window was in the background.
        Activated += (_, _) => { if (!_vm.ShowWelcome && !_vm.Saving) _vm.Navigate(_vm.Folder); };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BrowserViewModel.Notice))
                ShowRestoredButton.Visibility = _vm.LastRestoredPath is not null && _vm.Notice?.StartsWith("Restored") == true ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private static ItemRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as ItemRow;

    // ----- first run -----
    private void FillSuggestions(string? fromExplorer)
    {
        var picks = new List<string>();
        if (fromExplorer is not null) picks.Add(fromExplorer);
        foreach (var sf in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyPictures })
            picks.Add(Environment.GetFolderPath(sf));
        foreach (var p in picks.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            Suggestions.Children.Add(new CheckBox { Content = p, Tag = p, IsChecked = true, Margin = new Thickness(0, 0, 0, 6) });
        WelcomeWhere.Text = $"History will be kept in {_vm.Config.HistoryPath}, using up to 10% of that drive. You can change this in Settings.";
    }

    private void WelcomeProtect_Click(object sender, RoutedEventArgs e)
    {
        var chosen = Suggestions.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToList();
        if (chosen.Count == 0) { AddFolder_Click(sender, e); return; }
        foreach (var f in chosen) if (_vm.AddFolder(f) is { } problem) _vm.Error = $"{f}: {problem}";
        _ = _vm.SaveNowAsync();
    }

    // ----- protected folders -----
    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose folders to protect", Multiselect = true };
        if (dlg.ShowDialog(this) != true) return;
        foreach (var f in dlg.FolderNames)
            if (_vm.AddFolder(f) is { } problem) _vm.Error = $"{f}: {problem}";
        _ = _vm.SaveNowAsync();
    }

    private void ProtectCurrent_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.AddFolder(_vm.Folder) is { } problem) _vm.Error = problem;
        else _ = _vm.SaveNowAsync();
    }

    private void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if (FolderList.SelectedItem is not ProtectedFolder f) { _vm.Error = "Select a folder in the list first."; return; }
        var ok = MessageBox.Show(this, $"Stop protecting \"{f.Path}\"?\n\nNew changes won't be saved. History already saved stays until it ages out.",
            "Time Machine", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (ok == MessageBoxResult.OK) _vm.RemoveFolder(f);
    }

    private void FolderList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 1 && e.AddedItems[0] is ProtectedFolder f && !PathRules.IsInside(f.Path, _vm.Folder)) _vm.Navigate(f.Path);
    }

    // ----- navigation -----
    private void Up_Click(object sender, RoutedEventArgs e) => _vm.Up();

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = _vm.Folder, Title = "Choose a folder to look back in" };
        if (dlg.ShowDialog(this) == true) _vm.Navigate(dlg.FolderName);
    }

    private void FolderBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var text = FolderBox.Text.Trim();
        if (PathRules.VolumeOf(text) is not null) _vm.Navigate(text);
        else _vm.Error = "Type a folder on this PC, such as C:\\Users\\you\\Documents.";
    }

    private void Items_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Items.SelectedItem is ItemRow { CanOpenFolder: true } row) _vm.Navigate(_vm.LivePathOf(row));
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _vm.Navigate(_vm.LivePathOf(row));
    }

    // ----- restore -----
    private void OpenOld_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } row) return;
        try
        {
            if (_vm.CopyOldVersionForViewing(row) is { } path) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _vm.Error = $"Couldn't open the old version of \"{row.Name}\": {ex.Message}";
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _vm.Restore(row, toFolder: null);
    }

    private void RestoreTo_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } row) return;
        var dlg = new OpenFolderDialog { InitialDirectory = _vm.Folder, Title = $"Where should \"{row.Name}\" be restored?" };
        if (dlg.ShowDialog(this) == true) _vm.Restore(row, dlg.FolderName);
    }

    private void ShowRestored_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.LastRestoredPath is { } p) Process.Start("explorer.exe", $"/select,\"{p}\"")?.Dispose();
    }

    // ----- status actions -----
    private void CloseNotice_Click(object sender, RoutedEventArgs e) => _vm.Notice = null;
    private void CloseError_Click(object sender, RoutedEventArgs e) => _vm.Error = null;
    private async void SaveNow_Click(object sender, RoutedEventArgs e) => await _vm.SaveNowAsync();

    private async void FreeUp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new FreeUpWindow(_vm.Config.HistoryPath) { Owner = this };
        if (dlg.ShowDialog() == true) await _vm.FreeUpAsync(dlg.All);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsWindow(_vm.Config) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result is { } updated) _vm.ApplySettings(updated);
    }
}
