# Time Machine for Windows (working title)

Pick the folders you care about. Time Machine keeps a copy of every change, every hour, so you can go back to any earlier time, see what was deleted or changed, and restore it with one click.

Windows' File History does something similar but is clunky and has no timeline. This is the timeline.

## How it works

| Part | What it does |
|---|---|
| Background saver (`TimeMachine.exe --agent`) | Starts at sign-in (packaged: a startup task; dev build: the HKCU Run key). Every hour it walks the protected folders and copies files whose size or time changed, **only if their content is new**. Runs as the signed-in user: no admin rights, no service. |
| History folder | `objects\` holds each distinct file content once, named by its SHA-256 and read-only. `snapshots\*.json.gz` holds one small manifest per save (every file's path, size, time, hash). Unchanged and duplicate files cost nothing. A save where nothing changed isn't written. |
| Thinning and limits | Every save for 24 h, the newest per day for 30 days, the newest per week after that. History stays under a size limit (default 10% of its drive) by deleting the oldest saves; contents no save uses are deleted. If the history drive drops under 10% free, the oldest saves go first. |
| App window | Protected folders on the left, the folder as it was in the middle (Deleted / Changed / Same as now, with Restore and Open old version on each row), the history list on the right. Restores never overwrite: a taken name gets "(restored 14 Dec 2026 09.00)". |
| Explorer menu | **Browse history** on a folder, a file or a folder's background (packaged build). Explorer starts `TimeMachine.exe -ShellVerb` as a short-lived COM server (`ShellVerbServer.cs`), which opens the window there. |

Skipped on purpose: names in Settings ("node_modules", "*.tmp", downloads in progress...), links to other folders, and OneDrive files that are online-only (copying them would download them; their last saved version is kept).

History lives on the drive with the most free space other than the system drive (else `%USERPROFILE%\TimeMachine History`), changeable in Settings. On another drive it also survives the main drive failing.

## Build

Requires the .NET 10 SDK; Windows x64 to run (Core and tests also build and run on Linux/macOS).

```powershell
dotnet test                                   # unit tests
./publish.ps1                                 # publish\TimeMachine.exe
pwsh store-submit\build-store-package.ps1     # unsigned Store MSIX (needs the Windows SDK)
pwsh store-test\install-test.ps1              # signed local test install with the Explorer menu (admin PowerShell, Windows SDK)
```

`TimeMachine.exe --browse C:\path --select file.txt` opens a folder with a file selected, as the Explorer menu does.

## Release

Same as AutoSorting: push a `vX.Y.Z` tag. The `Release MSIX` workflow tests, stamps the version into `store-submit/AppxManifest.xml`, builds the unsigned MSIX and attaches it to a GitHub release. Upload it in Partner Center (see `store-submit/README.md`). The package needs only `runFullTrust`.

## Layout

```
src/TimeMachine.Core      history store, saver, retention, diff, paths, config (no UI, no Windows APIs)
src/TimeMachine.App       window, background saver, startup task, Explorer menu (WPF)
tests/TimeMachine.Tests   xUnit
store-submit/             MSIX manifest, logos, build script, Store checklist
store-test/               local signed test install
docs/plan.md              scope and open risks
```
