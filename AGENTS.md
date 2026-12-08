# MegaSchoen

## Coding Conventions

These conventions are enforced by `.editorconfig` and must be followed when writing code.

### C# Style

- **Use `var` everywhere** - Always use `var` instead of explicit types
- **Use file-scoped namespaces** - `namespace Foo;` not `namespace Foo { }`
- **Use language keywords** - `string`, `int`, `bool` not `String`, `Int32`, `Boolean`
- **Omit default access modifiers** - Don't write `private` for members or `internal` for types
- **No `this.` qualification** - Omit `this.` for fields, properties, methods, events
- **Use expression-bodied members** for simple accessors and properties
- **Use pattern matching** - Prefer `is null`, `is not null`, pattern matching over casts
- **Use null propagation** - `foo?.Bar` and `foo ?? default`
- **Use collection/object initializers** where applicable
- **Always use braces** for control flow statements
- **Private fields use camelCase** - `int _count;` (no `private` keyword)
- **Interfaces start with I** - `IDisplayService`
- **Types, methods, properties use PascalCase**

```csharp
// Good
class MyService                    // implicit internal
{
    readonly string _name;         // implicit private

    void DoWork() { }              // implicit private
    public void DoPublicWork() { } // explicit public (required)
}

// Bad
internal class MyService
{
    private readonly string _name;
    private void DoWork() { }
}
```

## Build Commands

### Linux (steamdeck / any Linux host)

The Windows guidance below does not apply on Linux. Everything except the MAUI
app and the native display projects builds and runs with plain `dotnet` (SDK is
user-local in `~/.dotnet`; `Directory.Build.props` sets `EnableWindowsTargeting`
on non-Windows hosts so the multi-TFM projects restore):

```bash
dotnet build MegaSchoen.Avalonia/MegaSchoen.Avalonia.csproj   # cross-platform sessions GUI
dotnet build AgentSessionsCLI/AgentSessionsCLI.csproj -f net10.0
dotnet build ClaudeHookBridge/ClaudeHookBridge.csproj -c Release -f net10.0
dotnet test Claude.Core.Tests/Claude.Core.Tests.csproj -f net10.0

# Run the GUI: launching the built apphost directly needs DOTNET_ROOT because
# .NET is user-local (immutable SteamOS rootfs); `dotnet run` does not.
DOTNET_ROOT=$HOME/.dotnet ./MegaSchoen.Avalonia/bin/Debug/net10.0/MegaSchoen.Avalonia
```

Event-driven state badges on Linux require the hook bridge registered in
`~/.claude/settings.json` pointing at `~/.local/bin/claude-hook-bridge` (a
wrapper that sets `DOTNET_ROOT` and execs the Release ClaudeHookBridge build).
The aislop formatting engine flags every C# file on a Linux checkout because
`.editorconfig` mandates CRLF while git stores LF (Windows checkouts get CRLF
via autocrlf and scan clean); ignore whole-file `csharp-formatting` findings
here and judge the other engines' output.

### Windows

Use MSBuild (not `dotnet build` — it can't build the native C++ dependency).

```bash
# Build the CLI
MSBuild.exe DisplayManagerCLI\DisplayManagerCLI.csproj -p:Configuration=Debug

# Build entire solution
MSBuild.exe MegaSchoen.sln -p:Configuration=Debug
```

**Use Visual Studio 18's MSBuild, not VS 2022's.** Only VS 18 ships the v145 native toolset *and* the .NET 10 SDK this solution needs; VS 2022's MSBuild resolves SDK 9.0.x and lacks v145, so it fails on both `DisplayManagerNative.vcxproj` (MSB8020 "v145 not found") and every net10 project (NETSDK1045 "does not support .NET 10"). Discover it with `vswhere -version "[18.0,19.0)"` (`scripts/Find-VisualStudioMSBuild.ps1`), which rejects a VS 2022-only machine with a prerequisite error; a bare `-latest` would pick VS 2022 there, and the install folder scheme flipped from year-based (`2022`) to sequential (`18`), so a numeric folder sort wrongly ranks `2022` above `18`. Build the **solution** (`MegaSchoen.sln`), never the bare `MegaSchoen.csproj` (the solution's platform mappings are what make it build). The `screenshot-editor.ps1` pipeline encodes this discovery.

PowerShell script tests live in `tests/*.Tests.ps1` and need Pester 5+ (Windows ships 3.4): `Import-Module Pester -MinimumVersion 5.0.0; Invoke-Pester -Path tests`.

**Stale incremental Release output crashes the app at startup.** If MegaSchoen.exe (Release) dies instantly with `0xc000027b` in `Microsoft.UI.Xaml.dll` (WER APPCRASH P7=`80131522`, TypeLoadException), the incremental Release `bin/obj` is mixing assemblies from before and after merged work. Wipe `MegaSchoen\bin\x64\Release` + `MegaSchoen\obj\x64\Release` and rebuild the solution clean (hit 2026-06-10 after three PRs landed between Release builds). The autostart daily-driver app runs from the Release output path, so rebuild Release after merging session-dashboard changes.

**`-p:Platform=x64` is no longer required.** The `.sln` maps every solution-level platform selection correctly: MegaSchoen (MAUI) always builds as `x64` (needed by `WindowsAppSDKSelfContained`), library projects always build as `AnyCPU`, and `DisplayManagerNative` always builds as `x64`. Passing the flag is harmless but redundant. IDE F5 also produces the right outputs without any config tweaks.

Output locations after a successful build:

- `MegaSchoen\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\MegaSchoen.exe` — **the MAUI app (authoritative path)**
- `DisplayManagerCLI\bin\Debug\net10.0\DisplayManagerCLI.exe` — display-management CLI (AnyCPU)
- `AgentSessionsCLI\bin\Debug\net10.0-windows10.0.26100.0\AgentSessionsCLI.exe` — active-agent-sessions CLI (AnyCPU, Windows TFM)
- `ClaudeHookBridge\bin\Debug\net10.0-windows10.0.26100.0\ClaudeHookBridge.exe` — hook bridge (AnyCPU)
- Library DLLs at `<project>\bin\Debug\...` (AnyCPU)

If `MegaSchoen\bin\Debug\` ever reappears, something has bypassed the solution mappings (e.g., a direct `dotnet build MegaSchoen.csproj`). It should not be produced by any normal workflow.

### Running the Display Manager CLI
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

### Running the Agent Sessions CLI
```bash
".\AgentSessionsCLI\bin\Debug\net10.0-windows10.0.26100.0\AgentSessionsCLI.exe" list                    # Spectre.Console live table (refreshes on FileSystemWatcher events)
".\AgentSessionsCLI\bin\Debug\net10.0-windows10.0.26100.0\AgentSessionsCLI.exe" list --json             # One-shot JSON snapshot, exit
".\AgentSessionsCLI\bin\Debug\net10.0-windows10.0.26100.0\AgentSessionsCLI.exe" list --json-stream      # NDJSON, one snapshot per --interval (default 1.5s)
".\AgentSessionsCLI\bin\Debug\net10.0-windows10.0.26100.0\AgentSessionsCLI.exe" focus <session-prefix>  # Bring matching window to foreground
```
Default `list` is pipe-aware: when stdout is redirected (e.g., `... | clip`) it emits one-shot JSON instead of an ANSI live table.

## Current Status (Last updated: 2026-06-10)

### ✅ Exotic-context Focus Merged (PR #20)

Focus now works for every session host context (merged to main 2026-06-10, all verified on-screen):

- **Plain terminal windows** - the original shell-pid terminal map.
- **Embedded IDE terminals** (Rider / VS Code / devenv) - ancestor walk from the windowless shell to the IDE's top-level window.
- **Remote ssh sessions** - `SSH_CONNECTION` client port over the NDJSON stream, mapped locally to the owning `ssh.exe` and its hosting terminal window (IPv4+IPv6). `tmux`/`mosh` degrade gracefully (no Focus).
- **Fresh and resumed sessions** - a process attaches even when the 30s start-time match misses, including multiple sessions sharing one cwd (resolved by causal start-order), not just single-process cwds.

See "Exotic-context session Focus" under Architecture Overview for the design.

### ✅ Active Claude Sessions Dashboard Working

**What's Working:**
- New `AgentSessionsCLI` binary with `list` (one-shot JSON / NDJSON stream / Spectre.Console live table showing mode + root + current cwd) and `focus <prefix>` verbs
- New MAUI Sessions tab (sibling to Display Manager via AppShell flyout) showing per-session cards: session title (Claude Code's generated `ai-title`, read from the transcript by `TranscriptTitleReader`; hidden when the session has none), state + Plan/Build/Auto mode badges, root/start cwd, current cwd, last-activity, a Copy-path button (copies the transcript `.jsonl` path to the clipboard; hidden for transcript-less sessions), Focus button, plus optional Refresh button
- Session mode is event-driven from Claude Code's hook `permission_mode`: `plan`→Plan, `auto`→Auto, and the documented execution-capable permission modes→Build. Missing or future values remain Unknown, including legacy state files until the session's next state-relevant hook.
- Sessions whose latest assistant response ends with the wrap skill's successful closing sentinel show as `Wrapped` (`WRAP` in the CLI). The successful transcript marker overrides the final `Stop` hook's `AwaitingInput`; interrupted wraps and sessions with later activity do not remain wrapped.
- Session enumeration is **source-of-truth-first** (inverted 2026-05-28, issue #9): session *identity* is the StateStore key / transcript filename (the real `session_id`) — never a guess about which terminal window owns which transcript. Live `claude.exe` processes (grouped by real cwd) serve two roles only: (a) a **liveness gate** — a session is live iff a claude process runs in its cwd, so waiting-on-user sessions stay listed with no timer (a blocked Claude is still a live process); and (b) a **best-effort window attach** for the Focus button (a process whose `StartTimeUtc` is within 30s of the transcript's creation, used ONLY to pick a window — never for identity). Windowless/headless sessions (`claude -p`, unresolved `--resume`) surface with `Window.IsZero` and a disabled Focus rather than being dropped. Shared-cwd is bounded by capping each cwd to its live-process count (freshest-by-mtime, a relative rank — no time cutoff). Subagent rollup retained. Slug collisions are disambiguated by the transcript's recorded first-line `cwd`.
- State classification is event-driven and authoritative (no time gates): every state-relevant hook event upserts the session's current state into a per-session file under `%LOCALAPPDATA%\MegaSchoen\needy-sessions\<sessionId>.json` (`permission_prompt`→`PendingPermission`; `Stop`/`idle_prompt`→`AwaitingInput`; `UserPromptSubmit`/`PreToolUse`/`PostToolUse`→`Working`; `SessionEnd`→delete). `PostToolUse` is what clears a stale `PendingPermission` once an approved tool runs. The classifier maps the stored reason directly except for a successful wrap transcript marker, which takes precedence; transcript tail-read otherwise serves only as the fallback for sessions that have no state file yet (`Working`/`Idle`). The store therefore holds entries for **all** live sessions including `Working`, so the cycler's "any waiting" filter uses `WaitingReason.IsNeedy()` (Permission/AwaitingInput) to exclude Working.
- Refresh is event-driven: two `FileSystemWatcher`s (`needy-sessions/*.json` directory + recursive on `~/.claude/projects/`) funnel into a `Channel<byte>` with 250ms debounce; no polling
- State store is sharded one-file-per-session (changed 2026-05-23 from a single shared `needy-sessions.json`) so concurrent `ClaudeHookBridge.exe` invocations don't contend or drop events. A per-session named `Mutex` (`Local\\MegaSchoen.Session.<sessionId>`) serializes within-session writes. MAUI app does a one-time legacy-file delete + zombie sweep at startup (deletes per-session files whose session ID has no corresponding live transcript).

**Key Implementation Details:**
- `ClaudeCycler.Core` was renamed to `Claude.Core` in this same work (it now owns more than the cycler)
- Cycler debug section moved from DisplayManagerPage to SessionsPage — conceptually belongs with sessions
- Win32 and Linux platform code wrapped behind `IClaudeProcessLocator` / `IClaudeWindowFocuser` interfaces; macOS impls are TODO

### ✅ Display Toggle Working

**What's Working:**
- Display detection and listing via CCD API (QueryDisplayConfig)
- Cross-adapter display switching (multi-GPU) via SDC_TOPOLOGY_SUPPLIED
- EDID-based monitor matching (survives GPU swaps and port changes)
- Profile save/load with hotkey preservation on overwrite
- Global hotkeys, system tray, and startup support (MAUI app)
- Profiles stored in `%APPDATA%\MegaSchoen\configs.json`

**Key Implementation Details:**
- Profiles store EDID hardware IDs (manufacturerId, productCodeId, serialNumber) — no unstable system handles
- Display matching: cascading EDID match (container ID → model+serial → model+date)
- Apply uses `SDC_TOPOLOGY_SUPPLIED | SDC_ALLOW_PATH_ORDER_CHANGES` — Windows restores full config from its topology database
- Path selection picks non-conflicting (adapter, sourceId) pairs to avoid clone conflicts
- Requires each profile's layout to have been manually configured at least once via Windows Display Settings

### ✅ Visual Layout Editor (verified-before-commit)

A drag-to-arrange layout editor opens in its own window per preset (**✎ Edit** on each preset card → `Application.Current.OpenWindow`, multi-instance). It edits a *draft* of the preset and only writes it back after the layout has been applied to live hardware and read back with **no drift** — a preset is never overwritten by an untested layout.

**What's Working:**
- Canvas of draggable monitor rectangles (`AbsoluteLayout` + `PanGestureRecognizer`); tap to select, drag to move, optional edge **snapping**, and a **Normalize** button (one primary, primary anchored at (0,0), overlaps pushed right; footprint respects rotation).
- Per-monitor **Set as Primary**, **Rotation** (0/90/180/270), and an **Advanced** panel for **resolution + refresh** populated from the monitor's enumerated supported modes.
- **Test → Stash → Commit** action bar. **Test** applies the draft and compares live config to it; **Commit** is enabled only after a clean Test, and editing afterward re-disables it (hash invalidation). **Stash** saves the draft without touching the preset; commit is blocked if the target preset was deleted elsewhere.

**Key Implementation Details:**
- The read-only `GetSupportedModesJson` query maps the first active manufacturer/product EDID match to a GDI source and enumerates supported resolution/refresh combinations. If the native library, export, query, or JSON is unavailable, the editor keeps the draft open, disables the empty Advanced picker, and shows a message without changing saved dimensions. ApplyConfiguration's historical second positioning/mode-patching call is currently absent; restoring it is a separate owner decision because it adds another topology-changing operation. Do not infer successful position or mode application from the existence of the restored modes query.
- The Windows package job resolves every DisplayManager.Core DllImport/LibraryImport targeting DisplayManagerNative in the freshly built x64 DLL. It never calls the resolved exports. MEGASCHOEN_NATIVE_TEST_DLL must identify that build's DLL; an absent DLL or export is a test failure on Windows. Hardware-free MAUI LayoutEditorModesTests compile the actual editor viewmodel and inject modes/live-display providers. They cover initialization failure, disabled/message state, recovery, stale-list clearing, and missing-library failure before selection. Do not run the screenshot suite or any live Test/apply action as part of this verification.
- Managed core (all in `DisplayManager.Core`, unit-tested): `LayoutDraft` model; `LayoutHasher` (stable order-independent SHA-256 over exactly the drift-compared fields, EDID-keyed); `LayoutNormalizer` (pure overlap/primary/origin normalization); `LayoutDraftStore` (one JSON file per preset under `%APPDATA%\MegaSchoen\layout-drafts\`, separate from `configs.json`); `LayoutCommitService` (the test→verify→commit gate; apply + drift + preset-existence injected for testability). The "verified" stamp is `LayoutHasher.Hash(draft)` recorded on a clean Test; `CanCommit` = stamp non-empty && equals the current draft's hash.
- Verify gate reuses Phase-1 `DisplayDriftService.CompareToLive`.
- Known follow-ups (need the multi-GPU rig to validate): canvas drag uses a DIP-agnostic scale (may need a DPI density factor at non-100% scaling); `TestAsync` applies synchronously on the UI thread (a multi-second GPU switch will block the editor window).

### 🎯 Next Steps

**Priority 1: Test GPU Swap Survival** (Display Manager)
- Verify EDID matching and topology database survive adapter LUID changes after GPU swap

**Priority 2: Identical Model Disambiguation** (Display Manager)
- Handle case where user has multiple monitors of the same model (deferred)

**Priority 3: Cross-platform Sessions Dashboard** - largely done 2026-07-19:
`MegaSchoen.Avalonia` ships the Sessions dashboard on Linux (verified on the
steamdeck), including local Focus via KWin DBus scripting on KDE and remote
ssh Focus via `LinuxSshSessionWindowResolver`. Remaining: non-KDE compositors,
macOS, and eventual Avalonia parity for the Display Manager page if the MAUI
app is ever to be retired.
- macOS impls of `IClaudeProcessLocator` / `IClaudeWindowFocuser` (interfaces in place; Linux impls shipped in `Claude.Core/Linux/`, macOS deferred)

## Architecture Overview

### Core Components

- **DisplayManagerNative** (C++ DLL) - Native Windows CCD API wrapper. Uses `QueryDisplayConfig` and `SetDisplayConfig` for display enumeration and control. Exports JSON-based display information.

- **DisplayManager.Core** (.NET 10 Library) - Managed wrapper around the native DLL via P/Invoke. Contains DisplayManager static class, DisplayInfo model, and profile services.

- **DisplayManagerCLI** (.NET 10 Console App) - Display CLI. Commands: list, apply, save, load, profiles, delete, config, raw.

- **Claude.Core** (.NET 10 Library) - Cycler + active-sessions primitives. `ActiveSessionEnumerator` is a provider-neutral coordinator over `ISessionSource`; `ClaudeSessionSource` owns the existing Claude transcript/state/process correlation and `CodexSessionSource` consumes opt-in native Codex lifecycle records from the same store. The library also owns `StateStore` (`needy-sessions.json`), `SessionLivenessVerifier`, `SlugEncoder`, `SessionStateClassifier`, `SessionRefreshLoop`, the `IClaudeProcessLocator` / `IClaudeWindowFocuser` interfaces, and Windows impls (`WindowsClaudeProcessLocator`, `WindowsClaudeWindowFocuser`). Win32 interop is in `Claude.Core/Interop/`. Was originally `ClaudeCycler.Core`; renamed when scope grew beyond cycling.

- **AgentSessionsCLI** (.NET 10 Console App, Windows + cross-platform TFMs) - Active-agent-sessions CLI, installed as `agent-sessions` on Linux sessions hosts (`claude-sessions` remains a compatibility launcher). `list` (default human / `--json` / `--json-stream`) + `focus <prefix>`. Uses `Spectre.Console` for live table.

- **ClaudeHookBridge** (.NET 10 Console App) - Claude Code hook receiver. Spawned by hooks; writes one file per session under `%LOCALAPPDATA%\MegaSchoen\needy-sessions\<sessionId>.json` via `Claude.Core.StateStore`.

- **MegaSchoen** (MAUI App) - Windows GUI. AppShell flyout with two pages: **Display Manager** (display profiles, save/apply/hotkeys) and **Claude Sessions** (live cards driven by `FileSystemWatcher` + bounded-channel debounce). Windows-only (every active feature is `#if WINDOWS`); the daily-driver autostart app.

- **MegaSchoen.Avalonia** (Avalonia App, net10.0) - Cross-platform sessions GUI (added 2026-07-19; runs on the steamdeck). Ports the MAUI Sessions page and its viewmodels onto Avalonia 12: same enumerator/state-store/refresh-loop backend from `Claude.Core` (net10.0 flavor), same event-driven watchers, plus remote-host NDJSON streams. Local Focus works on KDE via `LinuxClaudeWindowFocuser`, and remote (ssh) sessions resolve their window via `LinuxSshSessionWindowResolver` (see "Linux session Focus" below); non-Linux hosts still fall back to `NullSshSessionWindowResolver`. Viewmodels are deliberate ports, not shared code, because the MAUI originals are `#if WINDOWS` and the MAUI project can't compile on Linux; keep the two in sync when touching either.

- **Linux session Focus** (KDE Plasma) - On Linux, `WindowToken` carries the claude PID (stamped by `LinuxClaudeProcessLocator`), not a native handle: Wayland has no cross-client activation protocol, so `Claude.Core/Linux/LinuxClaudeWindowFocuser.cs` climbs the `/proc` ancestor chain (claude -> shell -> terminal emulator) and activates the nearest ancestor's window through KWin's DBus scripting interface (`org.kde.KWin /Scripting` loadScript/run/unloadScript of a generated `workspace.activeWindow` script, via `qdbus6`/`qdbus`). Rig-verified on SteamOS Plasma 6, 2026-07-19; end-to-end path is `AgentSessionsCLI focus <prefix>`, which is cross-platform. Limits: activates the terminal *window* (cannot select a Konsole tab), and no-ops silently on non-KDE compositors (returns false). Remote ssh Focus is handled by `Claude.Core/Linux/LinuxSshSessionWindowResolver.cs`, mirroring the Windows `SshSessionWindowResolver` design without a native TCP table API: it parses `/proc/net/tcp` and `/proc/net/tcp6` for the ESTABLISHED row whose local port matches the reported ssh client port, takes its socket inode, scans every process's `/proc/<pid>/fd/*` for a symlink to that inode to find the owning pid, rejects anything whose `comm` is not `ssh` (stale port reuse), and returns a PID-carrying `WindowToken` that `LinuxClaudeWindowFocuser` activates unchanged. Wired into `MegaSchoen.Avalonia/MainWindow.axaml.cs` behind `OperatingSystem.IsLinux()`.

### Key Files

- `DisplayManagerNative/DisplayManagerNative.cpp` - Native CCD API implementation
- `DisplayManager.Core/DisplayManager.cs` - P/Invoke wrappers
- `DisplayManager.Core/DisplayInfo.cs` - Display data model
- `DisplayManager.Core/Services/DisplayProfileService.cs` - Profile save/load/apply
- `DisplayManagerCLI/Program.cs` - Display CLI commands
- `Claude.Core/ActiveSessionEnumerator.cs` - Provider-neutral coordinator: enumerates every configured `ISessionSource`, merges snapshots, and globally attention/activity sorts them
- `Claude.Core/ClaudeSessionSource.cs` - Claude source-of-truth-first enumeration: (transcripts ∪ StateStore) keyed by real `session_id`, gated by process-presence liveness per cwd; preserves the transcript's first-line cwd as the root while surfacing the hook/process cwd as current; best-effort window attach for Focus (identity never depends on it)
- `Claude.Core/SessionStateClassifier.cs` - Pure-function state mapping: a successful wrap sentinel → `Wrapped`, otherwise stored `WaitingReason` → `SessionState` (Permission/AwaitingInput/Working), with transcript tail-read as the no-state-file fallback
- `Claude.Core/TranscriptTitleReader.cs` - Reads a session's generated title (the transcript `ai-title` entry, last-wins) via a bounded 256KB tail read; pure `ExtractTitle` + IO wrapper, both unit-tested
- `Claude.Core/HookDispatcher.cs` - Maps each Claude Code hook event to a state upsert/delete; churn-guarded so the per-tool `PostToolUse`/`PreToolUse` floods don't rewrite unchanged state
- `Claude.Core/SessionRefreshLoop.cs` - Consumes refresh signals from the bounded `Channel<byte>` and runs a supplied refresh action per tick (debounce + drain). Each iteration is individually guarded so a faulting tick logs and is skipped while the loop keeps consuming; only `OperationCanceledException` stops it. Extracted from `SessionsPageViewModel` so the resilience contract is unit-testable in the domain layer (issue #28)
- `Claude.Core/SlugEncoder.cs` - cwd → `~/.claude/projects/<slug>` directory naming
- `Claude.Core/AncestorWindowResolver.cs` - pure process-ancestor → first-windowed-ancestor walk (shared by embedded-IDE and ssh Focus; see "Exotic-context session Focus" below)
- `Claude.Core/SshSessionWindowResolver.cs` - ssh client port → owning `ssh.exe` pid → hosting terminal window (pure orchestration, Win32 injected)
- `Claude.Core/Windows/WindowsClaudeProcessLocator.cs` - `EnumerateLiveSessions()`: every live claude.exe (via `ProcessResolver`), each mapped to its parent shell's terminal window when one exists; windowless processes are **kept** (emitted with `WindowToken.Null`), not dropped, so headless sessions still count for liveness
- `Claude.Core/Windows/WindowsClaudeWindowFocuser.cs` - `BringToFront` via `Win32ForegroundHelper` (three-way `AttachThreadInput`)
- `AgentSessionsCLI/Commands/ListCommand.cs` - Three-mode list (human/JSON/NDJSON)
- `AgentSessionsCLI/Commands/FocusCommand.cs` - Unique-prefix focus
- `MegaSchoen/AppShell.xaml` - Two-entry flyout (Display Manager + Claude Sessions)
- `MegaSchoen/SessionsPage.xaml(.cs)` - Sessions UI; `OnAppearing` calls `_viewModel.Start()`; the app-lifetime singleton is not disposed on navigation, so watchers and tray alerts remain live
- `MegaSchoen/ViewModels/SessionsPageViewModel.cs` - FileSystemWatcher → bounded `Channel<byte>` → `SessionRefreshLoop` (250ms debounce → re-enumerate, per-tick guarded); idempotent `Start()`. `RefreshNow()` (initial load + Refresh button) is independently try/guarded
- `MegaSchoen/ViewModels/DisplayManagerPageViewModel.cs` - Display Manager UI logic

### Exotic-context session Focus

Focus works beyond the plain "claude in its own terminal window" case via two resolution paths sharing one primitive:

- **Shared primitive:** `AncestorWindowResolver.Resolve` walks the process-ancestor chain from a start pid to the first ancestor owning a visible top-level window. Pure and platform-neutral: Win32 is injected as delegates (parent-pid lookup + a prebuilt pid→window map), cycle-guarded and depth-bounded. A stop-set halts the climb *without* matching, so a standalone-terminal chain never resolves to explorer.exe (the desktop).
- **Embedded IDE terminals** (Rider / VS Code / devenv): claude descends from the IDE via a windowless shell, so the walk starts at the shell pid and climbs to the IDE's own top-level window.
- **Remote ssh sessions** (cmd/Windows Terminal → `ssh.exe` → remote claude): the Linux enumerator reads `/proc/<pid>/environ` for `SSH_CONNECTION` and serializes the client source port as `SshClientPort` on the NDJSON stream. Locally, `SshSessionWindowResolver` maps that port → owning pid via `TcpConnectionTable` (`GetExtendedTcpTable`), rejects any owner that is not `ssh` (stale port reuse), then ancestor-walks to the hosting terminal window. **Limitation:** claude inside remote `tmux`/`mosh` doesn't inherit `SSH_CONNECTION`, so those sessions list with Focus hidden (graceful degradation).

Rig-verified gotchas baked into the implementation (do not "simplify" these away):

- `ActiveSessionEnumerator.AssignProcesses` attributes a live process to each session (driving the window/title and `SshClientPort`) in three passes, each attaching ONLY on an unambiguous pairing (focusing the wrong terminal is worse than a disabled Focus button): (1) **confident start-time match** - a process whose StartTime is within 30s of the transcript's creation; (2) **causal forced-move** - a process can only have written a transcript created at or after the process started, so a session whose creation time has exactly one causally-plausible free process (StartTime <= creation) takes it even past the 30s tolerance, iterating so one assignment can force a peer's; (3) **last-one-standing** - when exactly one session and one process remain unattributed, elimination pairs them regardless of causality (covers a resumed session whose old transcript predates its restarted process). The 30s match misses in rig-verified ways: on Linux, .NET's `File.GetCreationTimeUtc` tracks mtime, so `TranscriptCreationTime` reads the statx birth time instead (`Claude.Core/Linux/LinuxFileBirthTime.cs`; falls back to mtime only on filesystems without btime - issue #37); on Windows, a freshly started claude writes no transcript until the first prompt, so either the freshest *old* transcript surfaces (resume - found via Rider) or the new transcript is created >30s after the process started (slow first prompt - found 2026-06-20 with two schoen-lab sessions sharing a cwd, both Focus-grayed). A shared cwd is no longer always best-effort: causal pass 2 attaches both sessions when their process start order is unambiguous; it still refuses when two-or-more processes are equally plausible (or none are) for a session.
- `TcpConnectionTable` queries **both** the IPv4 and IPv6 owner-pid tables - ssh to a link-local host runs over IPv6, and the AF_INET table alone finds nothing.
- The resolver's window map merges `GetTerminalWindowsByCmdPid` (keyed by shell pid) into `GetVisibleTopLevelWindowsByPid` (keyed by root-owner pid): a cmd/pwsh hosting ssh owns only a ConPTY pseudoconsole window whose root owner is the terminal host, so without the merge the ssh→cmd walk dead-ends.

### Native API Functions

```cpp
// Get all display paths as JSON array (includes EDID fields)
int GetAllDisplaysJson(char* buffer, int bufferSize);

// Apply a display configuration
// Takes JSON array of SavedDisplayConfig objects with:
//   - EDID fields (edidManufactureId, edidProductCodeId, edidSerialNumber) for matching
//   - width, height, positionX, positionY, refreshRate, rotation
// Matches by EDID, selects non-conflicting CCD paths, applies via SDC_TOPOLOGY_SUPPLIED
int ApplyConfiguration(const char* configJson);
```

### Build Configuration Notes

- Native C++ project has both Win32 and x64 configurations; solution mappings always select x64
- Post-build events copy DLL to dependent project output directories
- All .NET projects target .NET 10
- C++ project requires Visual Studio 18 (v145 platform toolset) with Windows 10 SDK
- Solution-level platform selection (`Any CPU` / `x64` / `x86`) is honored by the `.sln`: MegaSchoen always → x64, libraries always → AnyCPU, native always → x64

## Coverage gate (pr-crew)

CI (`.gitea/workflows/ci.yml`) measures Release line coverage with
`coverlet.msbuild` on the Windows runner from two test projects, merges both
Cobertura reports by file and line, and posts the merged `pr-crew/coverage`
commit status (threshold 80%; see schoen/pr-crew `docs/coverage-gate.md`):
- `Claude.Core.Tests` (`net10.0-windows10.0.26100.0` TFM): **Claude.Core**,
  excluding generated stubs and live-OS Win32 glue via `<ExcludeByFile>` in
  `Claude.Core.Tests/Claude.Core.Tests.csproj` (`net10.0` runs without coverage).
- `MegaSchoen.Avalonia.Tests` (`net10.0` TFM): the `<Include>`-filtered subset
  of **MegaSchoen.Avalonia** in `MegaSchoen.Avalonia.Tests/MegaSchoen.Avalonia.Tests.csproj`
  (not full app coverage).
DisplayManager.Core, the CLI entry points, and the MAUI UI are excluded.

Local Claude.Core-only coverage (Windows TFM, Debug; its percentage is not the
merged CI `pr-crew/coverage` percentage):

```pwsh
pwsh .claude/scripts/measure-coverage.ps1
```

`TEST-REPORT.md` at the repo root is a recorded snapshot, not current gate numbers.

## Quality gate: aislop

This project uses **aislop** as a deterministic quality gate for AI-written code
(narrative comments, swallowed exceptions, `as any`, dead stubs, oversized
functions, etc.) across TS/JS, Python, Go, Rust, Ruby, PHP, Java, and C#.

`aislop` is installed globally on this machine (pinned to the fork
`mtschoen/aislop`, which adds C#/roslynator support). Call the installed binary
directly — do NOT use `npx aislop`, which pulls upstream from npm with no C#
support:

- **Before declaring work complete**, run `aislop scan .` and address findings.
- **Before committing**, run `aislop scan --staged` (staged files only).
- `aislop fix` auto-clears mechanical issues (formatting, unused imports, dead
  code); `aislop fix --claude` hands the rest back with full context.
- `aislop ci .` is the gate — exits non-zero if the score drops below the
  threshold in `.aislop/config.yml`. Treat a failing gate like a failing test.

To refresh the pinned binary to the current fork pin:
`pnpm add -g --allow-build=aislop "git+https://gitea.fleet.sticktoitive.net/schoen/aislop.git#$(cat .aislop/fork-commit)"`

CI runs the same fork at the commit pinned in `.aislop/fork-commit` (cloned + built in the `Build + Test (Windows)` job; the
Gitea-registry @schoen/aislop package route is retired). The pin is bumped by the aislop fork's sync-consumers
workflow via PR; a manual bump is the same edit in `.aislop/fork-commit`.

## Native Codex lifecycle support

Codex hooks must include `harness: codex`; omitted harness values retain Claude
compatibility. `HookProcessIdentity` binds the bridge's nearest native Codex
ancestor to PID and process start time. `CodexSessionSource` joins only that
identity, without cwd guessing or transcript-directory scans. The bounded
`CodexTranscriptReader` reads native response_item/event_msg state transitions;
turn completion and interruption are not session death. Keep native terminal
approval notifications: Codex 0.160.0 PermissionRequest cannot distinguish
Guardian routing from a human prompt. CLI, MAUI, Avalonia, and tray cycling share
the Codex provider and existing focus services. Rebuild/deploy both the consumer
and its bridge together; `capabilities` is a read-only bridge readiness command.

## Cleaning the working tree

Use `git clean -ffxd` to check that a local checkout matches a fresh clone.
It deletes untracked files, including ignored files. Save any local
customizations you want to keep outside the checkout before cleaning, or
recreate them afterward. Do not use a custom exclude list: it leaves the
working tree unlike a fresh clone.

| Removed by `git clean -ffxd` | Restored by |
| --- | --- |
| `bin/`, `obj/`, `Debug/`, `Release/` | `init.ps1` / `init.sh` (NuGet restore) and `MSBuild.exe MegaSchoen.sln` / `dotnet build` |
| `.vs/`, `*.user` | Visual Studio on project open |
| `.claude/AISLOP.md`, `.claude/CLAUDE.md` | `aislop hook install claude --project` (run by `init.ps1` / `init.sh`) |
| `.claude/settings.local.json` | Not restored by init; restore from your backup or recreate local settings and approvals |
| `.aislop/*` (except tracked `config.yml` and `fork-commit`) | Next `aislop scan` |
| `TestResults/`, `coverage.cobertura*.xml` | `dotnet test` / `pwsh .claude/scripts/measure-coverage.ps1` |
| `scratch/` | `screenshot-editor.ps1` |

### Getting back to work after a clean

- **PowerShell (Windows):** `.\init.ps1` (add `-Build` to also run a Debug solution build)
- **Command Prompt (`cmd.exe`):** `.\init.bat` (keep the `.\` prefix - machines with `NoDefaultCurrentDirectoryInExePath=1` do not search the current directory for a bare `init.bat`)
- **Bash (Linux / macOS):** `./init.sh` (add `--build` to also build `MegaSchoen.Avalonia`, `AgentSessionsCLI`, and `ClaudeHookBridge`)

Init does not run host-wide provisioning. If you need to reapply managed
auto-memory, run `schoen-lab-onboard apply auto-memory` (or
`schoen-lab apply auto-memory`) separately. This is a host-wide operation:
it updates user settings and applies only managed auto-memory settings to
registered checkouts. It does not recover local approvals or other
customizations, and it does not write settings to unregistered clones.

**Prerequisites checked (reported only, never installed):** Windows checks for
`dotnet` (.NET 10 SDK), Visual Studio 18 64-bit `MSBuild.exe` (via `vswhere`),
and `aislop`; Linux/macOS checks for `dotnet` (including `~/.dotnet/dotnet`) and
`aislop`.
