# MegaSchoen

Dumping ground for various cross-platform utilities. Two functions live here today:

- **Display Manager** (Windows-only) - save and switch between monitor configurations.
- **Claude Sessions** (Windows + Linux) - a live dashboard for active Claude Code and opt-in native Codex sessions.

## Display Manager (Windows-only)

A Windows display profile manager that lets you save and quickly switch between different monitor configurations.

![MegaSchoen UI](Screenshots/MegaSchoen-UI.png)

## Features

- **Save Display Profiles** - Capture your current monitor arrangement including resolution, position, refresh rate, and rotation
- **Quick Profile Switching** - Apply saved profiles with one click to switch between configurations (e.g., "Work" vs "Gaming" vs "TV Only")
- **Global Hotkeys** - Assign keyboard shortcuts (e.g., Ctrl+Alt+1) to instantly switch profiles
- **System Tray** - Runs in the background with quick access to profiles from the tray icon
- **Start with Windows** - Optional startup registration to have hotkeys ready when you log in
- **Single Instance** - Only one instance runs; launching again brings the existing window to focus
- **Multi-GPU Support** - Works with displays connected to different graphics adapters
- **Extend Mode** - Properly restores extended desktop layouts (not mirrored)
- **Portrait Mode Support** - Preserves monitor rotation settings

## Use Cases

- Switch between a multi-monitor work setup and a single TV for gaming/media
- Toggle portrait monitors on/off while preserving rotation
- Quickly disable secondary displays for screen sharing
- Restore complex multi-monitor arrangements after disconnecting displays

## Installation

Download the latest release or build from source.

### Building from Source

**Requirements:**
- Visual Studio 18 (not 2022) with C++ and .NET MAUI workloads - it's the one that ships both the v145 native toolset and the .NET 10 SDK this solution needs
- Windows 10 SDK
- .NET 10

Build the solution with MSBuild (not `dotnet build` - it can't build the native C++ dependency). See `AGENTS.md` ("Build Commands") for the full details, including why the VS version matters and where each project's output lands.

```powershell
# Build the entire solution
MSBuild.exe MegaSchoen.sln -p:Configuration=Debug

# Or build just the Display Manager CLI
MSBuild.exe DisplayManagerCLI/DisplayManagerCLI.csproj -p:Configuration=Debug
```

## Usage

### GUI Application

Launch `MegaSchoen.exe` for the graphical interface:

1. **Current Displays** - Shows all connected monitors with their current settings
2. **Save Current Arrangement** - Enter a name and save your current display configuration
3. **Saved Profiles** - Lists all saved profiles with options to:
   - **Set Hotkey** - Assign a global hotkey (e.g., Ctrl+Alt+1) to this profile
   - **Apply** - Switch to this display configuration
   - **Overwrite** - Update the profile with current settings
   - **Delete** - Remove the profile
4. **Settings** - Configure minimize-to-tray and start-with-Windows options

**System Tray:** Closing the window minimizes to the system tray. Right-click the tray icon for quick profile access or to exit.

### Command Line Interface

```powershell
DisplayManagerCLI.exe list              # List all displays
DisplayManagerCLI.exe save "My Profile" # Save current config as a profile
DisplayManagerCLI.exe load "My Profile" # Load and apply a saved profile
DisplayManagerCLI.exe profiles          # List all saved profiles
DisplayManagerCLI.exe raw               # Show raw JSON display data
```

Profiles are stored in `%APPDATA%\MegaSchoen\configs.json` by default. Set
`MEGASCHOEN_PROFILE_DATA_DIRECTORY` to keep `configs.json` and the shared
post-resume cooldown timestamp in another directory for portable or isolated
CLI runs.

## Display Manager Project Structure

- **DisplayManagerNative** (C++ DLL) - Windows CCD API wrapper for display enumeration and configuration
- **DisplayManager.Core** (.NET 10) - Managed wrapper with profile management
- **DisplayManagerCLI** (.NET 10) - Command-line interface
- **MegaSchoen** (MAUI) - Cross-platform GUI (currently Windows-only for display features)
- **MegaSchoen.Avalonia** (.NET 10) - Cross-platform sessions GUI; on Windows it
  also registers saved display-profile hotkeys, runs as a single tray-resident
  instance, and supports HKCU login autostart

## How Display Manager Works

MegaSchoen uses the Windows [CCD (Connecting and Configuring Displays) API](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/ccd-apis) to:

1. Query all display paths via `QueryDisplayConfig`
2. Store configuration data (resolution, position, refresh rate, rotation) per monitor
3. Apply configurations via `SetDisplayConfig` with unique source IDs for extend mode

Monitors are identified by their hardware device path, which remains stable across reboots.

## Claude Sessions (Windows + Linux)

A live dashboard for active Claude Code sessions - see at a glance which sessions are working, waiting on a permission prompt, or idle and waiting for input, and jump straight to the terminal window hosting one.

**Features:**

- **State Badges** - each session shows its current state (Working, PendingPermission, AwaitingInput), computed from Claude Code hook events, not a timer
- **Session Titles** - Claude Code's generated session title, read straight from the transcript
- **Cwd and Last Activity** - at a glance for every live session
- **Subagent Rollup** - subagent sessions roll up under their parent
- **Focus** - brings the terminal window hosting a session to the foreground (Windows: ancestor-window walk, including embedded IDE terminals and remote ssh sessions; Linux/steamdeck: verified with a KWin-based focuser)
- **Copy Path** - copies a session's transcript path to the clipboard
- **Attention Sound** - an off-by-default toggle, "Play a sound when a session needs me" (on the MAUI Sessions page and in the Avalonia window footer; the choice is saved in `%LOCALAPPDATA%\MegaSchoen\attention-sound.json` and shared by both apps). While the app runs on Windows, any session the page shows (local, remote-host or Codex) beeps high once when it enters PendingPermission, and beeps lower once after it has been AwaitingInput for 3 continuous minutes. Windows Avalonia currently alerts for the remote sessions it displays; native local session discovery is not wired there. Sessions already blocked when the app starts or the toggle is switched on stay silent. No sound on Linux

**Three frontends, one backend:**

- **MegaSchoen Sessions tab** (MAUI, Windows) - live cards driven by a `FileSystemWatcher`
- **MegaSchoen.Avalonia** - a cross-platform Avalonia app with the same session cards, verified on Linux/steamdeck; its Windows x64 build also supplies tray/autostart, single-instance activation, and saved display-profile hotkeys
- **AgentSessionsCLI** (`agent-sessions`) - `list` (Spectre.Console live table, one-shot `--json`, or NDJSON `--json-stream`) and `focus <session-prefix>`, cross-platform

All three read from the same source of truth: `ClaudeHookBridge`, a small console app that Claude Code's hooks invoke on every event, writing one state file per session that the frontends watch and re-render from. See `AGENTS.md` ("Architecture Overview") for the full component breakdown.

`ActiveSessionEnumerator` combines provider-neutral `ISessionSource`
implementations; `ClaudeSessionSource` is currently the only configured
provider. This is the extension point for adding other coding agents without
changing dashboard or CLI consumers.

To provision a Linux sessions host, run `scripts/setup-sessions-host.sh` on that
host. It installs `agent-sessions` and retains `claude-sessions` as a
compatibility launcher for existing remote-host configurations.

## License

MIT

## Native Codex sessions

The existing ClaudeHookBridge also accepts lifecycle input carrying
`"harness": "codex"`. Use schoen-lab's opt-in `codex-notifications` feature to
discover the existing Claude bridge command and provision passive native hooks.
Deploy both the bridge and dashboard from this revision first; a standalone
bridge update cannot teach an older dashboard about Codex. `ClaudeHookBridge
capabilities` reports `codex_notifications: 1` for installer readiness checks.
On Windows build the full solution with Visual Studio 18 MSBuild so the embedded
bridge and the app stay together. On Linux build/deploy ClaudeHookBridge,
AgentSessionsCLI, and the Avalonia dashboard with .NET 10.

Codex records use the existing per-session StateStore with an explicit harness,
PID, process start identity, native transcript path, and turn id. Legacy records
without a harness remain Claude records. CodexSessionSource requires that exact
native process to remain alive, including when multiple sessions share a working
directory. Focus uses the existing Windows terminal/ancestor-window and Linux
PID/KWin routing when the attached native owner has a resolvable terminal
ancestor. A shared daemon may not identify the exact interactive TUI window;
focus support depends on that owner-to-terminal mapping. CLI JSON and remote
snapshots retain the harness field.

Working and AwaitingInput states come from native lifecycle hooks and a bounded
256 KiB tail of the native response_item/event_msg JSONL. Later recognized
transcript events supersede older hooks; trailing metadata and partial writes
are ignored. Task completion and interruption mean AwaitingInput, not process
death. SessionEnd removes the state record; process disappearance hides a stale
record. A session appears after its first forwarded hook, without scanning Codex
history or copying transcripts into Claude folders.

PermissionRequest in Codex 0.160.0 runs before automated versus human approval
routing and provides no reliable human-wait flag. This integration therefore
keeps native terminal approval notifications and does not synthesize a permission
badge. Hook trust remains a native `/hooks` review step. Test or replay bridge
input with `MEGASCHOEN_STATE_DIR` and `LOCALAPPDATA` directed to a disposable
folder; the live app does not need to be restarted for isolated CLI verification.
