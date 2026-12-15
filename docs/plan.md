# Plan

The full plan lives in the project's Claude doc "Time Machine for Windows: plan and MVP". This is the short version kept with the code.

## MVP

- [x] Core: path mapping, folder diff, retention, restore naming, protocol (unit tested)
- [x] Service: scheduled snapshots, pruning of owned snapshots, named pipe
- [x] App: folder picker, timeline strip, change badges, preview (text, images), Restore and Restore to
- [x] Explorer right-click "Browse history" on folders, files and folder backgrounds (packaged build)
- [x] CI and tag release, unsigned MSIX build
- [ ] First run on a real PC: protection on, snapshots appear, restore a deleted file, Explorer menu shows and opens the right folder
- [ ] Packaged smoke test (as AutoSorting's `smoke-test-packaged.ps1`)
- [ ] Store name, identity, listing screenshots

## Later

- Tray icon with status and Snapshot now
- Search a file name across all snapshots
- Compare two versions side by side
- Pro add-on

## Risks

- **Service in a Store package.** Needs the restricted capabilities `packagedServices` and `localSystemServices`. If certification refuses them: drop the service, register a SYSTEM scheduled task from the app once (one UAC prompt) that takes and prunes snapshots and writes the snapshot list to `%ProgramData%\TimeMachine\snapshots.json` for the app to read.
- **Reading snapshots as a standard user.** The design relies on NTFS permissions inside the snapshot, which is how Windows' own Previous Versions tab works. To verify on a standard (non-admin) account in the first real run.
- **Space.** Shadow storage is capped at 10% of the drive; Windows deletes the oldest snapshots when it fills, including System Restore points.
