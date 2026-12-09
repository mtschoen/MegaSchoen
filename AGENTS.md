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

Use MSBuild (not `dotnet build`; it cannot build the native C++ dependency). Build the **solution**, never the bare `MegaSchoen.csproj` (the solution's platform mappings make it build; they map MegaSchoen to x64, libraries to AnyCPU, `DisplayManagerNative` to x64, so `-p:Platform=x64` is redundant).

```bash
MSBuild.exe DisplayManagerCLI\DisplayManagerCLI.csproj -p:Configuration=Debug   # CLI only
MSBuild.exe MegaSchoen.sln -p:Configuration=Debug                               # everything
```

**Use Visual Studio 18's MSBuild, not VS 2022's.** Only VS 18 ships the v145 native toolset and the .NET 10 SDK; VS 2022 fails with MSB8020 (`DisplayManagerNative.vcxproj`) and NETSDK1045 (every net10 project). Discover it with `vswhere -version "[18.0,19.0)"` (`scripts/Find-VisualStudioMSBuild.ps1`, which rejects a VS 2022-only machine); never use `-latest` or a numeric folder sort (`2022` sorts above `18`). `screenshot-editor.ps1` encodes this discovery.

PowerShell script tests live in `tests/*.Tests.ps1` and need Pester 5+ (Windows ships 3.4): `Import-Module Pester -MinimumVersion 5.0.0; Invoke-Pester -Path tests`.

**Stale incremental Release output crashes the app at startup** (`0xc000027b` in `Microsoft.UI.Xaml.dll`, WER P7=`80131522`, TypeLoadException): wipe `MegaSchoen\bin\x64\Release` and `MegaSchoen\obj\x64\Release` and rebuild the solution clean. The autostart daily-driver app runs from the Release output, so rebuild Release after merging session-dashboard changes.

Outputs:

- `MegaSchoen\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\MegaSchoen.exe` - the MAUI app (authoritative path)
- `DisplayManagerCLI\bin\Debug\net10.0\DisplayManagerCLI.exe`
- `AgentSessionsCLI\bin\Debug\net10.0-windows10.0.26100.0\AgentSessionsCLI.exe`
- `ClaudeHookBridge\bin\Debug\net10.0-windows10.0.26100.0\ClaudeHookBridge.exe`

A `MegaSchoen\bin\Debug\` directory means something bypassed the solution mappings (e.g. a direct `dotnet build MegaSchoen.csproj`).

Set `MEGASCHOEN_PROFILE_DATA_DIRECTORY` to keep `configs.json` and the post-resume cooldown timestamp in another directory for portable or isolated CLI runs (default: profiles in `%APPDATA%\MegaSchoen`, cooldown state in `%LOCALAPPDATA%\MegaSchoen`).

## Reference docs

Read on demand:

- `docs/architecture.md` - projects, key files, native API, build configuration notes.
- `docs/sessions-dashboard.md` - active-sessions behavior, state classification, Focus (Windows, Linux KDE, ssh, IDE terminals), Agent Sessions CLI usage.
- `docs/display-manager.md` - display profiles, Display Manager CLI usage, Visual Layout Editor, open items.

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
directly; do NOT use `npx aislop`, which pulls upstream from npm with no C#
support:

- **Before declaring work complete**, run `aislop scan .` and address findings.
- **Before committing**, run `aislop scan --staged` (staged files only).
- `aislop fix` auto-clears mechanical issues (formatting, unused imports, dead
  code); `aislop fix --claude` hands the rest back with full context.
- `aislop ci .` is the gate - exits non-zero if the score drops below the
  threshold in `.aislop/config.yml`. Treat a failing gate like a failing test.

To refresh the pinned binary to the current fork pin:
`pnpm add -g --allow-build=aislop "git+https://gitea.fleet.sticktoitive.net/schoen/aislop.git#$(cat .aislop/fork-commit)"`

CI runs the same fork at the commit pinned in `.aislop/fork-commit` (cloned + built in the `Build + Test (Windows)` job). The pin is bumped by the aislop fork's sync-consumers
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
