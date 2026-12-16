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
        // Opened from Explorer's "Browse history": start in that folder, with the right-clicked file selected.
        var launch = LaunchArgs.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
        if (launch.Folder is not null && Directory.Exists(launch.Folder)) _vm.Navigate(launch.Folder);
        Loaded += async (_, _) =>
        {
            await _vm.LoadAsync();
            if (launch.Select is not null && _vm.Rows.FirstOrDefault(r => string.Equals(r.Name, launch.Select, StringComparison.OrdinalIgnoreCase)) is { } row)
            {
                Items.SelectedItem = row;
                Items.ScrollIntoView(row);
            }
        };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BrowserViewModel.Notice))
                ShowRestoredButton.Visibility = _vm.LastRestoredPath is not null && _vm.Notice?.StartsWith("Restored") == true ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private static ItemRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as ItemRow;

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
        if (SnapshotPaths.VolumeOf(text) is not null) _vm.Navigate(text);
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

    private void CloseNotice_Click(object sender, RoutedEventArgs e) => _vm.Notice = null;
    private void CloseError_Click(object sender, RoutedEventArgs e) => _vm.Error = null;

    private async void SaveNow_Click(object sender, RoutedEventArgs e) => await _vm.SaveNowAsync();
    private async void TurnOn_Click(object sender, RoutedEventArgs e) => await _vm.TurnOnAsync();

    private async void FreeUp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new FreeUpWindow(_vm.Drive.TrimEnd('\\'), _vm.Usage) { Owner = this };
        if (dlg.ShowDialog() == true) await _vm.FreeUpAsync(dlg.All);
    }

    private async void Exclusions_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Status is not { } st) return;
        var dlg = new ExclusionsWindow(st) { Owner = this };
        if (dlg.ShowDialog() == true) await _vm.SetExclusionsAsync(dlg.Result, dlg.ResultUseDefaults);
    }

    private void WelcomeLater_Click(object sender, RoutedEventArgs e) => Welcome.Visibility = Visibility.Collapsed;

    private async void WelcomeTurnOn_Click(object sender, RoutedEventArgs e)
    {
        Welcome.Visibility = Visibility.Collapsed;
        await _vm.TurnOnAsync(@"C:\");
    }
}
