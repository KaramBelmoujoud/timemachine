using System.Windows;

namespace TimeMachine.App;

public partial class FreeUpWindow : Window
{
    public FreeUpWindow(string drive, string usage)
    {
        InitializeComponent();
        Title1.Text = string.IsNullOrEmpty(usage) ? $"Free up space on drive {drive}" : $"History on drive {drive} uses {usage}";
    }

    /// <summary>True: delete everything. False: keep today's saves.</summary>
    public bool All => DeleteAll.IsChecked == true;

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
