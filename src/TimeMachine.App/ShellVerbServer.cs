using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using TimeMachine.Core;

namespace TimeMachine.App;

// ---------------------------------------------------------------------------------------------------------------------------------------
// File Explorer's right-click menu: "Browse history" on a folder, a file, or the empty space inside a folder.
//
// Same pattern as AutoSorting: Windows 11 only lists a command in the top-level menu (not under "Show more options") when it is an
// IExplorerCommand that a *packaged* app declares in its manifest (store-submit\AppxManifest.xml: windows.fileExplorerContextMenus +
// windows.comServer). Explorer starts TimeMachine.exe as an out-of-process COM server with "-ShellVerb". It does no work of its own:
// Invoke starts a normal TimeMachine.exe with "--browse <folder> [--select <file>]", and the server exits once Explorer is done with it.
//
// Not available in the plain (unpackaged) exe: it has no package identity for Windows to register this against.
// ---------------------------------------------------------------------------------------------------------------------------------------

[GeneratedComInterface, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    void BindToHandler(IntPtr pbc, in Guid bhid, in Guid riid, out IntPtr ppv);
    void GetParent(out IntPtr ppsi);
    void GetDisplayName(uint sigdnName, out IntPtr ppszName);
    void GetAttributes(uint mask, out uint attribs);
    void Compare(IntPtr psi, uint hint, out int order);
}

[GeneratedComInterface, Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
internal partial interface IShellItemArray
{
    void BindToHandler(IntPtr pbc, in Guid bhid, in Guid riid, out IntPtr ppvOut);
    void GetPropertyStore(int flags, in Guid riid, out IntPtr ppv);
    void GetPropertyDescriptionList(IntPtr keyType, in Guid riid, out IntPtr ppv);
    void GetAttributes(int attribFlags, uint mask, out uint attribs);
    void GetCount(out uint count);
    void GetItemAt(uint index, out IShellItem item);
    void EnumItems(out IntPtr ppenumShellItems);
}

[GeneratedComInterface, Guid("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9")]
internal partial interface IExplorerCommand
{
    void GetTitle(IShellItemArray? items, out IntPtr name);
    void GetIcon(IShellItemArray? items, out IntPtr icon);
    void GetToolTip(IShellItemArray? items, out IntPtr tip);
    void GetCanonicalName(out Guid guid);
    void GetState(IShellItemArray? items, int okToBeSlow, out int state);
    void Invoke(IShellItemArray? items, IntPtr bindCtx);
    void GetFlags(out int flags);
    void EnumSubCommands(out IntPtr commands);
}

[GeneratedComInterface, Guid("00000001-0000-0000-c000-000000000046")]
internal partial interface IClassFactory
{
    [PreserveSig] int CreateInstance(IntPtr outer, in Guid riid, out IntPtr obj);
    [PreserveSig] int LockServer(int @lock);
}

/// <summary>The single "Browse history" command. Hidden for anything that is not one file or folder on a local drive.</summary>
[GeneratedComClass]
internal sealed partial class BrowseHistoryCommand : IExplorerCommand
{
    private const int Enabled = 0, Hidden = 2;

    public void GetTitle(IShellItemArray? items, out IntPtr name)
    {
        ShellVerbServer.Touch();
        name = Marshal.StringToCoTaskMemUni("Browse history");
    }

    public void GetIcon(IShellItemArray? items, out IntPtr icon)
    {
        if (Environment.ProcessPath is not { } exe) throw new NotImplementedException();
        icon = Marshal.StringToCoTaskMemUni(exe + ",0");
    }

    public void GetToolTip(IShellItemArray? items, out IntPtr tip) => tip = Marshal.StringToCoTaskMemUni("See earlier versions on a timeline and restore them");

    public void GetCanonicalName(out Guid guid) => guid = new Guid("3e2c7b55-0f6a-4b1e-9d2c-6a1f0c8e5b01");

    public void GetState(IShellItemArray? items, int okToBeSlow, out int state)
    {
        ShellVerbServer.Touch();
        var (path, _) = Selected(items);
        state = path is not null && SnapshotPaths.VolumeOf(path) is not null ? Enabled : Hidden;
    }

    public void Invoke(IShellItemArray? items, IntPtr bindCtx)
    {
        ShellVerbServer.Touch();
        var (path, isFolder) = Selected(items);
        if (path is null || Environment.ProcessPath is not { } exe) return;
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in LaunchArgs.For(path, isFolder)) psi.ArgumentList.Add(a);
        Process.Start(psi)?.Dispose();
    }

    public void GetFlags(out int flags) => flags = 0;

    public void EnumSubCommands(out IntPtr commands) => throw new NotImplementedException();

    /// <summary>The one file or folder that was right-clicked (or the folder whose background was); nothing when several are selected.</summary>
    private static (string? Path, bool IsFolder) Selected(IShellItemArray? items)
    {
        if (items is null) return (null, false);
        items.GetCount(out var n);
        if (n != 1) return (null, false);
        items.GetItemAt(0, out var item);
        item.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out var raw);
        try
        {
            var path = Marshal.PtrToStringUni(raw);
            if (string.IsNullOrEmpty(path)) return (null, false);
            if (Directory.Exists(path)) return (path, true);
            return File.Exists(path) ? (path, false) : (null, false);
        }
        finally { Marshal.FreeCoTaskMem(raw); }
    }
}

[GeneratedComClass]
internal sealed partial class CommandFactory : IClassFactory
{
    public int CreateInstance(IntPtr outer, in Guid riid, out IntPtr obj)
    {
        ShellVerbServer.Touch();
        obj = IntPtr.Zero;
        if (outer != IntPtr.Zero) return unchecked((int)0x80040110); // CLASS_E_NOAGGREGATION
        var unknown = ShellVerbServer.Wrappers.GetOrCreateComInterfaceForObject(new BrowseHistoryCommand(), CreateComInterfaceFlags.None);
        try { return Marshal.QueryInterface(unknown, in riid, out obj); }
        finally { Marshal.Release(unknown); }
    }

    public int LockServer(int @lock) { ShellVerbServer.Touch(); return 0; }
}

/// <summary>Runs the exe as the menu's COM server: registers the class, stays while Explorer uses it, then exits.</summary>
internal static partial class ShellVerbServer
{
    /// <summary>Must equal the com:Class Id and the verb Clsid in AppxManifest.xml.</summary>
    public static readonly Guid Clsid = new("b7d4a8e2-3c19-4f6b-a5d0-2e8c9f1a7b64");

    internal static readonly StrategyBasedComWrappers Wrappers = new();
    private static long _lastActivity = Stopwatch.GetTimestamp();

    /// <summary>Explorer starts the server with "-Embedding"; the manifest also passes "-ShellVerb".</summary>
    public static bool IsServerLaunch(string[] args) =>
        args.Any(a => a.TrimStart('-', '/').Equals("Embedding", StringComparison.OrdinalIgnoreCase)
                   || a.TrimStart('-', '/').Equals("ShellVerb", StringComparison.OrdinalIgnoreCase));

    public static void Touch() => Interlocked.Exchange(ref _lastActivity, Stopwatch.GetTimestamp());

    public static int Run()
    {
        // Main is [STAThread] (for WPF); a class registered from an STA only works while that thread pumps messages, so serve from an MTA thread.
        var result = 1;
        var server = new Thread(() => result = Serve()) { IsBackground = false };
        server.SetApartmentState(ApartmentState.MTA);
        server.Start();
        server.Join();
        return result;
    }

    private static int Serve()
    {
        var factory = Wrappers.GetOrCreateComInterfaceForObject(new CommandFactory(), CreateComInterfaceFlags.None);
        var clsid = Clsid;
        if (CoRegisterClassObject(in clsid, factory, 0x4 /* CLSCTX_LOCAL_SERVER */, 1 /* REGCLS_MULTIPLEUSE */, out var cookie) < 0) return 1;
        Touch();
        while (Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastActivity)) < TimeSpan.FromSeconds(60)) Thread.Sleep(1000);
        CoRevokeClassObject(cookie);
        return 0;
    }

    [LibraryImport("ole32.dll")] private static partial int CoRegisterClassObject(in Guid clsid, IntPtr unk, uint context, uint flags, out uint cookie);
    [LibraryImport("ole32.dll")] private static partial int CoRevokeClassObject(uint cookie);
}
