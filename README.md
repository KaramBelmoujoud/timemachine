# Time Machine for Windows (working title)

A visual timeline browser over Windows Volume Shadow Copies. Pick a folder, scrub back through hourly snapshots, see what was deleted or changed since each one, preview the old version and restore it with one click.

Windows already keeps shadow copies (that is what *Previous Versions* uses), but only when System Restore runs, and there is no way to browse them over time. Time Machine takes its own snapshots on a schedule, thins them out Time Machine style, and puts a timeline on top.

## How it works

| Part | What it does | Rights |
|---|---|---|
| `TimeMachine.Service` | Windows service. Takes a snapshot of each protected drive every hour, prunes the ones it took (hourly for 24 h, daily for 14 days, then weekly; at most 48 per drive, about 2 months back), and answers the app over a named pipe with snapshot **metadata only**. | LocalSystem |
| `TimeMachine` (app) | WPF window with the Fluent theme. Lists a folder as it was at the selected snapshot, compared with now, with a preview pane and Restore / Restore to. | The signed-in user |
| Explorer menu | **Browse history** on a folder, a file or the empty space inside a folder (Windows 11 top-level menu). Explorer starts `TimeMachine.exe -ShellVerb` as a short-lived COM server (declared in `store-submit/AppxManifest.xml`, code in `ShellVerbServer.cs`), which opens the browser with `--browse <folder> [--select <file>]`. Packaged (MSIX) build only. | The signed-in user |
| `TimeMachine.Core` | Snapshot model, path mapping, folder diff, retention, restore naming, pipe protocol. No Windows APIs; unit tested. | |

The app reads files out of the snapshot (`\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopyN\...`) itself, so normal NTFS permissions apply: you can only see and restore what you could open anyway. The service never reads or returns file contents. Restores never overwrite: if the name is taken, the copy is called `report (restored 14 Dec 2026 09.00).docx`.

Pipe access is limited to interactive (signed-in) users; network logons are denied. *Snapshot now* is rate-limited to once every 5 minutes.

## Build

Requires the .NET 10 SDK, Windows x64 to run (Core and tests also build and run on Linux/macOS).

```powershell
dotnet test                  # unit tests
./publish.ps1                # both exes into .\publish
pwsh store-submit\build-store-package.ps1   # unsigned Store MSIX (needs the Windows SDK)
```

**Test install with the Explorer menu** (signed with a local test certificate, admin PowerShell, needs the Windows SDK):

```powershell
pwsh store-test\install-test.ps1            # build, sign, install; removes a dev-installed service first
pwsh store-test\install-test.ps1 -Uninstall # remove it again
```

Dev install of the service only, without the MSIX (no Explorer menu), from an elevated PowerShell:

```powershell
sc.exe create TimeMachine binPath= "$PWD\publish\TimeMachine.Service.exe" start= auto
sc.exe start TimeMachine
```

Then run `publish\TimeMachine.exe`, pick a folder and click **Turn on protection**. `TimeMachine.exe --browse C:\path --select file.txt` opens a folder with a file selected, as the Explorer menu does.

## Release

Same as AutoSorting: push a `vX.Y.Z` tag. The `Release MSIX` workflow tests, stamps the version into `store-submit/AppxManifest.xml`, builds the unsigned MSIX and attaches it to a GitHub release. Upload it in Partner Center (see `store-submit/README.md`).

## Layout

```
src/TimeMachine.Core      logic (no UI, no Windows APIs)
src/TimeMachine.Service   snapshot service (WMI: Win32_ShadowCopy, Win32_ShadowStorage)
src/TimeMachine.App       timeline browser (WPF)
tests/TimeMachine.Tests   xUnit
store-submit/             MSIX manifest, logos, build script, Store checklist
docs/plan.md              MVP scope and open risks
```
