# Architecture

Reference for MegaSchoen's projects, key files and build configuration. Linked from AGENTS.md.

### Core Components

- **DisplayManagerNative** (C++ DLL) - Native Windows CCD API wrapper. Uses `QueryDisplayConfig` and `SetDisplayConfig` for display enumeration and control. Exports JSON-based display information.

- **DisplayManager.Core** (.NET 10 Library) - Managed wrapper around the native DLL via P/Invoke. Contains DisplayManager static class, DisplayInfo model, and profile services.

- **DisplayManagerCLI** (.NET 10 Console App) - Display CLI. Commands: list, apply, save, load, profiles, delete, config, raw.

- **Claude.Core** (.NET 10 Library) - Cycler + active-sessions primitives. `ActiveSessionEnumerator` is a provider-neutral coordinator over `ISessionSource`; `ClaudeSessionSource` owns the existing Claude transcript/state/process correlation and `CodexSessionSource` consumes opt-in native Codex lifecycle records from the same store. The library also owns `StateStore` (one file per session under `needy-sessions/`), `SessionLivenessVerifier`, `SlugEncoder`, `SessionStateClassifier`, `SessionRefreshLoop`, the `IClaudeProcessLocator` / `IClaudeWindowFocuser` interfaces, and Windows impls (`WindowsClaudeProcessLocator`, `WindowsClaudeWindowFocuser`). Win32 interop is in `Claude.Core/Interop/`.

- **AgentSessionsCLI** (.NET 10 Console App, Windows + cross-platform TFMs) - Active-agent-sessions CLI, installed as `agent-sessions` on Linux sessions hosts (`claude-sessions` remains a compatibility launcher). `list` (default human / `--json` / `--json-stream`) + `focus <prefix>`. Uses `Spectre.Console` for live table.

- **ClaudeHookBridge** (.NET 10 Console App) - Claude Code hook receiver. Spawned by hooks; writes one file per session under `%LOCALAPPDATA%\MegaSchoen\needy-sessions\<sessionId>.json` via `Claude.Core.StateStore`.

- **MegaSchoen** (MAUI App) - Windows GUI. AppShell flyout with two pages: **Display Manager** (display profiles, save/apply/hotkeys) and **Claude Sessions** (live cards driven by `FileSystemWatcher` + bounded-channel debounce). Windows-only (every active feature is `#if WINDOWS`); the daily-driver autostart app.

- **MegaSchoen.Avalonia** (Avalonia App, net10.0) - Cross-platform sessions GUI. Ports the MAUI Sessions page and its viewmodels onto Avalonia 12: same enumerator/state-store/refresh-loop backend from `Claude.Core` (net10.0 flavor), same event-driven watchers, plus remote-host NDJSON streams. Local Focus works on KDE via `LinuxClaudeWindowFocuser`, and remote (ssh) sessions resolve their window via `LinuxSshSessionWindowResolver` (see "Linux session Focus" below); non-Linux hosts still fall back to `NullSshSessionWindowResolver`. Viewmodels are deliberate ports, not shared code, because the MAUI originals are `#if WINDOWS` and the MAUI project can't compile on Linux; keep the two in sync when touching either.

- **Linux session Focus** (KDE Plasma) - On Linux, `WindowToken` carries the claude PID (stamped by `LinuxClaudeProcessLocator`), not a native handle: Wayland has no cross-client activation protocol, so `Claude.Core/Linux/LinuxClaudeWindowFocuser.cs` climbs the `/proc` ancestor chain (claude -> shell -> terminal emulator) and activates the nearest ancestor's window through KWin's DBus scripting interface (`org.kde.KWin /Scripting` loadScript/run/unloadScript of a generated `workspace.activeWindow` script, via `qdbus6`/`qdbus`). Verified on SteamOS Plasma 6; end-to-end path is `AgentSessionsCLI focus <prefix>`, which is cross-platform. Limits: activates the terminal *window* (cannot select a Konsole tab), and no-ops silently on non-KDE compositors (returns false). Remote ssh Focus is handled by `Claude.Core/Linux/LinuxSshSessionWindowResolver.cs`, mirroring the Windows `SshSessionWindowResolver` design without a native TCP table API: it parses `/proc/net/tcp` and `/proc/net/tcp6` for the ESTABLISHED row whose local port matches the reported ssh client port, takes its socket inode, scans every process's `/proc/<pid>/fd/*` for a symlink to that inode to find the owning pid, rejects anything whose `comm` is not `ssh` (stale port reuse), and returns a PID-carrying `WindowToken` that `LinuxClaudeWindowFocuser` activates unchanged. Wired into `MegaSchoen.Avalonia/SessionServices.cs` behind `OperatingSystem.IsLinux()`.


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
- `Claude.Core/SessionRefreshLoop.cs` - Consumes refresh signals from the bounded `Channel<byte>` and runs a supplied refresh action per tick (debounce + drain). Each iteration is individually guarded so a faulting tick logs and is skipped while the loop keeps consuming; only `OperationCanceledException` stops it.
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
