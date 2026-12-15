# Microsoft Store submission

Same pipeline as AutoSorting: an unsigned `.msix` built by `build-store-package.ps1` (locally, or by the `Release MSIX` workflow on a `vX.Y.Z` tag), uploaded by hand in Partner Center, signed by the Store.

## Before the first upload

1. In Partner Center (StyrO account), **reserve the app name**. "Time Machine" is Apple's trademark, so the Store name must be different; the repo can keep the working title.
2. Copy **Identity Name**, **Publisher** and **PublisherDisplayName** from the app's *Product identity* page into `AppxManifest.xml`, and the display names too.
3. Upload as a **private flighted submission** first. The package uses the restricted capabilities `packagedServices` and `localSystemServices` to install the snapshot service; certification may question them. Paste the justification from the comment in `AppxManifest.xml` into *Notes for certification*.

If certification refuses the service, the fallback is in `docs/plan.md`: drop the service extension, and register a SYSTEM scheduled task from the app once (one UAC prompt) that takes and prunes snapshots.

## Build

```powershell
pwsh store-submit\build-store-package.ps1
```

Raise `Version` in `AppxManifest.xml` for every submission; its last number must stay `0`. The release workflow stamps it from the tag.

## Partner Center checklist

- **Properties:** category *Utilities & tools*; privacy policy URL (the app collects and sends nothing).
- **Age rating:** questionnaire, no objectionable content.
- **Store listing:** description, at least one 1920x1080 screenshot, 300x300 icon (`source/icon-256.png` is a placeholder), search terms such as *backup, restore, previous versions, file history, snapshot*.
- **Notes for certification:** the service justification above.
