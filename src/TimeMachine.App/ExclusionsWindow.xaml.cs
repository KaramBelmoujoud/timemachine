using System.Collections.ObjectModel;
using System.Windows;
using Microsoft.Win32;
using TimeMachine.Core;

namespace TimeMachine.App;

public partial class ExclusionsWindow : Window
{
    private readonly ObservableCollection<string> _folders;

    public ExclusionsWindow(ServiceStatus status)
    {
        InitializeComponent();
        _folders = new ObservableCollection<string>(status.ExcludedFolders);
        Folders.ItemsSource = _folders;
        UseDefaults.IsChecked = status.UseDefaultExclusions;
        DefaultsText.Text = string.Join(", ", status.DefaultExclusions);
    }

    public IReadOnlyList<string> Result => _folders.ToList();
    public bool ResultUseDefaults => UseDefaults.IsChecked == true;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose a folder to leave out of history", Multiselect = true };
        if (dlg.ShowDialog(this) != true) return;
        foreach (var f in dlg.FolderNames)
        {
            var n = Exclusions.Normalize(f);
            if (n is null) { MessageBox.Show(this, $"\"{f}\" can't be skipped. Pick a folder, not a whole drive.", "Skipped folders"); continue; }
            if (!_folders.Contains(n, StringComparer.OrdinalIgnoreCase)) _folders.Add(n);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (Folders.SelectedItem is string s) _folders.Remove(s);
    }

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
