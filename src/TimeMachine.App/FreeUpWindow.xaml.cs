using System.Windows;

namespace TimeMachine.App;

public partial class FreeUpWindow : Window
{
    public FreeUpWindow(string historyPath)
    {
        InitializeComponent();
        Body.Text = $"History keeps old and deleted versions of your files in {historyPath}. Deleting older saves gives back the space of "
                  + "versions no remaining save needs. Your current files are never touched.";
    }

    /// <summary>True: delete everything. False: keep today's saves.</summary>
    public bool All => DeleteAll.IsChecked == true;

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
