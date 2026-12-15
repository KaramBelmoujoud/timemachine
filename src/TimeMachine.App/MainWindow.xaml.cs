using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace TimeMachine.App;

public partial class MainWindow : Window
{
    private static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico" };
    private static readonly HashSet<string> TextExt = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".csv", ".json", ".xml", ".log", ".ini", ".cs", ".js", ".ts", ".py", ".html", ".css", ".ps1", ".yml", ".yaml" };
    private const long MaxPreviewBytes = 2 * 1024 * 1024;

    private readonly BrowserViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        // Opened from Explorer's "Browse history": start in that folder, with the right-clicked file selected.
        var launch = Core.LaunchArgs.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
        if (launch.Folder is not null && Directory.Exists(launch.Folder)) _vm.Navigate(launch.Folder);
        Loaded += async (_, _) =>
        {
            await _vm.LoadAsync();
            if (launch.Select is not null && _vm.Rows.FirstOrDefault(r => string.Equals(r.Name, launch.Select, StringComparison.OrdinalIgnoreCase)) is { } row)
            {
                Items.SelectedItem = row;
                Items.ScrollIntoView(row);
                Items.Focus();
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Left && Keyboard.Modifiers == ModifierKeys.Control) { _vm.Index--; e.Handled = true; }
            if (e.Key == Key.Right && Keyboard.Modifiers == ModifierKeys.Control) { _vm.Index++; e.Handled = true; }
        };
    }

    private void Up_Click(object sender, RoutedEventArgs e) => _vm.Up();
    private void Older_Click(object sender, RoutedEventArgs e) => _vm.Index--;
    private void Newer_Click(object sender, RoutedEventArgs e) => _vm.Index++;

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = _vm.Folder, Title = "Choose a folder to browse" };
        if (dlg.ShowDialog(this) == true) _vm.Navigate(dlg.FolderName);
    }

    private void FolderBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (SnapshotPathsOk(FolderBox.Text)) _vm.Navigate(FolderBox.Text.Trim());
        else _vm.Message = "Type a folder path on a local drive, such as C:\\Users\\you\\Documents.";
    }

    private static bool SnapshotPathsOk(string p) => Core.SnapshotPaths.VolumeOf(p.Trim()) is not null;

    private void Items_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Items.SelectedItem is ItemRow { IsDirectory: true } row) _vm.Navigate(_vm.LivePathOf(row));
    }

    private void Items_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => ShowPreview(Items.SelectedItem as ItemRow);

    private void ShowPreview(ItemRow? row)
    {
        PreviewImage.Visibility = PreviewText.Visibility = Visibility.Collapsed;
        PreviewHint.Visibility = Visibility.Visible;
        PreviewHint.Text = "Select a file to preview it as it was.";
        if (row is null || row.IsDirectory) return;
        // Preview the version in the snapshot when it has one, otherwise the current file.
        var path = row.Entry.Then is not null ? _vm.SnapshotPathOf(row) : _vm.LivePathOf(row);
        if (path is null) return;
        var ext = Path.GetExtension(row.Name);
        try
        {
            if (new FileInfo(path).Length > MaxPreviewBytes) { PreviewHint.Text = "Too large to preview."; return; }
            if (ImageExt.Contains(ext))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(path); bmp.EndInit();
                PreviewImage.Source = bmp;
                PreviewImage.Visibility = Visibility.Visible;
                PreviewHint.Visibility = Visibility.Collapsed;
            }
            else if (TextExt.Contains(ext))
            {
                PreviewText.Text = File.ReadAllText(path);
                PreviewText.Visibility = Visibility.Visible;
                PreviewHint.Visibility = Visibility.Collapsed;
            }
            else PreviewHint.Text = "No preview for this kind of file.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            PreviewHint.Text = "Couldn't open this file: " + ex.Message;
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e) => RestoreSelected(toFolder: null);

    private void RestoreTo_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = _vm.Folder, Title = "Restore to…" };
        if (dlg.ShowDialog(this) == true) RestoreSelected(dlg.FolderName);
    }

    private void RestoreSelected(string? toFolder)
    {
        var rows = Items.SelectedItems.OfType<ItemRow>().Where(r => r.CanRestore).ToList();
        if (rows.Count == 0) { _vm.Message = "Select the files or folders to restore."; return; }
        var when = _vm.Current?.Local ?? DateTime.Now;
        var done = new List<string>();
        try
        {
            foreach (var r in rows)
            {
                var src = _vm.SnapshotPathOf(r) ?? throw new IOException("This item isn't in the snapshot.");
                var target = toFolder is null ? _vm.LivePathOf(r) : Path.Combine(toFolder, r.Name);
                done.Add(Restorer.Restore(src, target, r.IsDirectory, when));
            }
            _vm.Message = null;
            MessageBox.Show(this, done.Count == 1 ? $"Restored to {done[0]}" : $"Restored {done.Count} items.", "Time Machine");
            _vm.Navigate(_vm.Folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _vm.Message = $"Restored {done.Count} of {rows.Count}. Stopped at an error: {ex.Message}";
        }
    }

    private async void SnapshotNow_Click(object sender, RoutedEventArgs e) => _vm.Message = await _vm.SnapshotNowAsync();
    private async void Protect_Click(object sender, RoutedEventArgs e) => _vm.Message = await _vm.ProtectDriveAsync();
}
