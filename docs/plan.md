# Plan

The full plan lives in the project's Claude doc "Time Machine for Windows: plan and MVP". This is the short version kept with the code.

## Design change (16 Dec 2026)

The first version used Windows shadow copies (VSS) of whole drives through a LocalSystem service. Testing showed two problems: shadow
copies are per drive, so you can't protect only some folders, and deleting a big file (a game) didn't free its space until the
saves holding it aged out. Time Machine now keeps its own copies of the folders you choose (content-addressed, deduplicated),
with a background saver running as the user. No service, no admin rights, and only `runFullTrust` in the Store package.

## MVP

- [x] History store: copy-on-change, dedup by SHA-256, per-save manifests, thinning, size limit, garbage collection (unit tested)
- [x] Background saver at sign-in, hourly, skips in-use files until next time, skips OneDrive online-only files
- [x] App: protected folders, Deleted / Changed / Same as now, Restore, Open old version, Free up space, Settings
- [x] Explorer right-click "Browse history" (packaged build)
- [x] CI and tag release, unsigned MSIX build, local signed test install
- [ ] Real-PC test of the new version: first save of a big folder, restore, Explorer menu, startup at sign-in
- [ ] Store name, identity, listing screenshots

## Later

- Copy history to an external or network drive (a real backup)
- Tray icon with status and Save now
- Search a file name across all saves
- Compare two versions side by side
- Pro add-on

## Risks

- **First save of a big folder** copies everything once (an 8 GB ISO costs 8 GB). The welcome screen suggests Documents, Desktop and Pictures, not Downloads.
- **Files open all the time** (some databases, Outlook .pst) may be skipped every run. To check on real use; a shadow copy of just that moment could be added later.
- **Startup task activation**: the packaged saver is recognised by its activation kind; to verify on a real sign-in.
