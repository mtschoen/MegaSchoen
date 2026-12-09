# Display Manager

Reference for display profiles, the CLI and the Visual Layout Editor. Linked from AGENTS.md.

## Display profiles

- Display detection and listing via CCD API (QueryDisplayConfig)
- Cross-adapter display switching (multi-GPU) via SDC_TOPOLOGY_SUPPLIED
- EDID-based monitor matching (survives GPU swaps and port changes)
- Profile save/load with hotkey preservation on overwrite
- Global hotkeys, system tray, and startup support (MAUI app)
- Profiles stored in `%APPDATA%\MegaSchoen\configs.json`

- Profiles store EDID hardware IDs (manufacturerId, productCodeId, serialNumber) - no unstable system handles
- Display matching: cascading EDID match (container ID → model+serial → model+date)
- Apply uses `SDC_TOPOLOGY_SUPPLIED | SDC_ALLOW_PATH_ORDER_CHANGES` - Windows restores full config from its topology database
- Path selection picks non-conflicting (adapter, sourceId) pairs to avoid clone conflicts
- Requires each profile's layout to have been manually configured at least once via Windows Display Settings

## Running the Display Manager CLI

```bash
".\DisplayManagerCLI\bin\Debug\net10.0\DisplayManagerCLI.exe" list              # List all displays
".\DisplayManagerCLI\bin\Debug\net10.0\DisplayManagerCLI.exe" save "My Profile" # Save current config
".\DisplayManagerCLI\bin\Debug\net10.0\DisplayManagerCLI.exe" load "My Profile" # Load a profile
".\DisplayManagerCLI\bin\Debug\net10.0\DisplayManagerCLI.exe" profiles          # List all profiles
".\DisplayManagerCLI\bin\Debug\net10.0\DisplayManagerCLI.exe" raw               # Show raw JSON
```

Set `MEGASCHOEN_PROFILE_DATA_DIRECTORY` to keep `configs.json` and the shared
post-resume cooldown timestamp in another directory for portable or isolated
CLI runs. Without the override, profiles remain under `%APPDATA%\MegaSchoen`
and cooldown state under `%LOCALAPPDATA%\MegaSchoen`.

## Visual Layout Editor (verified-before-commit)

A drag-to-arrange layout editor opens in its own window per preset (**✎ Edit** on each preset card → `Application.Current.OpenWindow`, multi-instance). It edits a *draft* of the preset and only writes it back after the layout has been applied to live hardware and read back with **no drift** - a preset is never overwritten by an untested layout.

- Canvas of draggable monitor rectangles (`AbsoluteLayout` + `PanGestureRecognizer`); tap to select, drag to move, optional edge **snapping**, and a **Normalize** button (one primary, primary anchored at (0,0), overlaps pushed right; footprint respects rotation).
- Per-monitor **Set as Primary**, **Rotation** (0/90/180/270), and an **Advanced** panel for **resolution + refresh** populated from the monitor's enumerated supported modes.
- **Test → Stash → Commit** action bar. **Test** applies the draft and compares live config to it; **Commit** is enabled only after a clean Test, and editing afterward re-disables it (hash invalidation). **Stash** saves the draft without touching the preset; commit is blocked if the target preset was deleted elsewhere.

- The read-only `GetSupportedModesJson` query maps the first active manufacturer/product EDID match to a GDI source and enumerates supported resolution/refresh combinations. If the native library, export, query, or JSON is unavailable, the editor keeps the draft open, disables the empty Advanced picker, and shows a message without changing saved dimensions. ApplyConfiguration has no second positioning/mode-patching call (adding one is an owner decision because it adds another topology-changing operation). Do not infer successful position or mode application from the existence of the modes query.
- The Windows package job resolves every DisplayManager.Core DllImport/LibraryImport targeting DisplayManagerNative in the freshly built x64 DLL. It never calls the resolved exports. MEGASCHOEN_NATIVE_TEST_DLL must identify that build's DLL; an absent DLL or export is a test failure on Windows. Hardware-free MAUI LayoutEditorModesTests compile the actual editor viewmodel and inject modes/live-display providers. They cover initialization failure, disabled/message state, recovery, stale-list clearing, and missing-library failure before selection. Do not run the screenshot suite or any live Test/apply action as part of this verification.
- Managed core (all in `DisplayManager.Core`, unit-tested): `LayoutDraft` model; `LayoutHasher` (stable order-independent SHA-256 over exactly the drift-compared fields, EDID-keyed); `LayoutNormalizer` (pure overlap/primary/origin normalization); `LayoutDraftStore` (one JSON file per preset under `%APPDATA%\MegaSchoen\layout-drafts\`, separate from `configs.json`); `LayoutCommitService` (the test→verify→commit gate; apply + drift + preset-existence injected for testability). The "verified" stamp is `LayoutHasher.Hash(draft)` recorded on a clean Test; `CanCommit` = stamp non-empty && equals the current draft's hash.
- Verify gate reuses Phase-1 `DisplayDriftService.CompareToLive`.
- Known follow-ups (need the multi-GPU rig to validate): canvas drag uses a DIP-agnostic scale (may need a DPI density factor at non-100% scaling); `TestAsync` applies synchronously on the UI thread (a multi-second GPU switch will block the editor window).

## Open items

- Verify EDID matching and the topology database survive adapter LUID changes after a GPU swap.
- Disambiguate multiple monitors of the same model.
