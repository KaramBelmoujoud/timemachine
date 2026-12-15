namespace TimeMachine.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Started by Explorer for its right-click menu (packaged build): serve the menu, show no window.
        if (ShellVerbServer.IsServerLaunch(args)) return ShellVerbServer.Run();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
