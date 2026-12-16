using Microsoft.Win32;

namespace TimeMachine.App;

/// <summary>
/// Starts the background saver at sign-in. Packaged (Store) build: the manifest's startup task, which Windows launches without
/// arguments, so the launch is recognised by its activation kind. Unpackaged dev build: the HKCU Run key with --agent.
/// </summary>
internal static class Startup
{
    public const string TaskId = "TimeMachineAgent"; // must equal the StartupTask TaskId in AppxManifest.xml
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsPackaged
    {
        get
        {
            try { _ = Windows.ApplicationModel.Package.Current.Id; return true; }
            catch (InvalidOperationException) { return false; }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    public static bool LaunchedByStartupTask()
    {
        if (!IsPackaged) return false;
        try { return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
        catch (Exception) { return false; }
    }

    public static async Task EnableAsync()
    {
        try
        {
            if (IsPackaged)
            {
                var task = await Windows.ApplicationModel.StartupTask.GetAsync(TaskId);
                if (task.State == Windows.ApplicationModel.StartupTaskState.Disabled) await task.RequestEnableAsync();
            }
            else if (Environment.ProcessPath is { } exe)
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                key.SetValue("TimeMachine", $"\"{exe}\" {Agent.Arg}");
            }
        }
        catch (Exception) { /* the app still starts the saver whenever it opens */ }
    }
}
