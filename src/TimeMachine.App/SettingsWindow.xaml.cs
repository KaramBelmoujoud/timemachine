using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TimeMachine.Core;

namespace TimeMachine.App;

public partial class SettingsWindow : Window
{
    private const long GB = 1024L * 1024 * 1024;
    private readonly AppConfig _cfg;

    public SettingsWindow(AppConfig cfg)
    {
        InitializeComponent();
        _cfg = cfg;
        HistoryBox.Text = cfg.HistoryPath;
        LimitBox.Text = cfg.MaxBytes > 0 ? (cfg.MaxBytes / (double)GB).ToString("0.#", CultureInfo.CurrentCulture) : "";
        IntervalBox.SelectedItem = IntervalBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == cfg.IntervalMinutes.ToString(CultureInfo.InvariantCulture))
                                   ?? IntervalBox.Items[2];
        SkipBox.Text = string.Join(", ", cfg.SkipNames);
    }

    public AppConfig? Result { get; private set; }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Where should history be kept?" };
        if (dlg.ShowDialog(this) == true) HistoryBox.Text = Path.Combine(dlg.FolderName, "TimeMachine History");
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string? problem = null;
        var history = HistoryBox.Text.Trim();
        if (_cfg.Folders.Any(f => PathRules.IsInside(f, history) || PathRules.IsInside(history, f)))
            problem = "History can't be kept inside a protected folder (or contain one).";
        long max = 0;
        if (LimitBox.Text.Trim() is { Length: > 0 } t)
        {
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out var gb) && gb >= 1) max = (long)(gb * GB);
            else problem = "Enter the space limit as a number of GB (at least 1), or leave it empty.";
        }
        if (problem is not null) { Problem.Text = problem; Problem.Visibility = Visibility.Visible; return; }

        var minutes = int.Parse((string)((ComboBoxItem)IntervalBox.SelectedItem).Tag, CultureInfo.InvariantCulture);
        var skip = SkipBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        Result = _cfg with { HistoryPath = history, MaxBytes = max, IntervalMinutes = minutes, SkipNames = skip };
        DialogResult = true;
    }
}
