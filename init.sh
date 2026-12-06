#!/usr/bin/env bash
set -euo pipefail

BUILD=0
for arg in "$@"; do
    case "$arg" in
        --build) BUILD=1 ;;
        -h|--help)
            echo "Usage: ./init.sh [--build]"
            echo "Restores a MegaSchoen checkout after a fresh clone or 'git clean -ffxd'."
            exit 0
            ;;
        *)
            echo "Unknown argument: $arg" >&2
            exit 2
            ;;
    esac
done

REPO_ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
cd "$REPO_ROOT"

completed=()
missing=()

# 1. Prerequisite check (report only; never install)
DOTNET_BIN=""
dotnet_ver=""
dotnet_sdk_version() {
    local candidate="$1" version
    [ -x "$candidate" ] || return 1
    version="$("$candidate" --version 2>/dev/null)" || return 1
    [[ "$version" =~ ^([0-9]+)\. ]] || return 1
    (( BASH_REMATCH[1] >= 10 )) || return 1
    printf '%s\n' "$version"
}

if command -v dotnet >/dev/null 2>&1; then
    candidate="$(command -v dotnet)"
    if dotnet_ver="$(dotnet_sdk_version "$candidate")"; then
        DOTNET_BIN="$candidate"
    fi
fi
if [ -z "$DOTNET_BIN" ] && [ -x "${HOME}/.dotnet/dotnet" ]; then
    if dotnet_ver="$(dotnet_sdk_version "${HOME}/.dotnet/dotnet")"; then
        DOTNET_BIN="${HOME}/.dotnet/dotnet"
    fi
fi

if [ -n "$DOTNET_BIN" ]; then
    echo "[ok] dotnet ${dotnet_ver}"
else
    echo "[missing] dotnet (.NET 10 SDK or newer required; also checked ~/.dotnet/dotnet)"
    missing+=("dotnet (.NET 10 SDK or newer)")
fi

AISLOP_BIN=""
if command -v aislop >/dev/null 2>&1; then
    AISLOP_BIN="$(command -v aislop)"
    aislop_ver="$("$AISLOP_BIN" --version 2>/dev/null || true)"
    echo "[ok] aislop ${aislop_ver}"
else
    echo "[missing] aislop (optional for local scan/hook docs; see AGENTS.md to install the pinned fork)"
    missing+=("aislop (pinned fork)")
fi

# 2. Package restore (cross-platform projects supported on Linux/macOS)
if [ -n "$DOTNET_BIN" ]; then
    echo "Restoring cross-platform .NET projects..."
    for proj in \
        MegaSchoen.Avalonia/MegaSchoen.Avalonia.csproj \
        MegaSchoen.Avalonia.Tests/MegaSchoen.Avalonia.Tests.csproj \
        AgentSessionsCLI/AgentSessionsCLI.csproj \
        ClaudeHookBridge/ClaudeHookBridge.csproj \
        Claude.Core.Tests/Claude.Core.Tests.csproj \
        DisplayManager.Core.Tests/DisplayManager.Core.Tests.csproj
    do
        "$DOTNET_BIN" restore "$proj" --nologo -v minimal
    done
    completed+=("Restored NuGet packages for cross-platform .NET projects")
else
    echo "Skipping package restore (dotnet is not available)."
fi

# 3. Regenerate aislop agent docs (.claude/AISLOP.md, .claude/CLAUDE.md)
if [ -n "$AISLOP_BIN" ]; then
    echo "Running aislop hook install claude --project..."
    "$AISLOP_BIN" hook install claude --project
    completed+=("Regenerated .claude/AISLOP.md and .claude/CLAUDE.md via aislop")

    # 4. Settings line-ending normalization guard (scoped strictly to .claude/settings.json)
    if command -v git >/dev/null 2>&1; then
        if git diff --quiet -- .claude/settings.json \
            && git diff --cached --quiet -- .claude/settings.json \
            && [ -n "$(git status --porcelain -- .claude/settings.json)" ]; then
            git checkout -- .claude/settings.json
            completed+=("Restored line-ending-only diff on .claude/settings.json")
        fi
    fi
else
    echo "Skipping aislop hook install (aislop not on PATH)."
fi

# 5. Optional build
if [ "$BUILD" -eq 1 ]; then
    if [ -z "$DOTNET_BIN" ]; then
        echo "Cannot run --build without dotnet." >&2
        exit 1
    fi
    echo "Building cross-platform projects..."
    "$DOTNET_BIN" build MegaSchoen.Avalonia/MegaSchoen.Avalonia.csproj --no-restore
    "$DOTNET_BIN" build AgentSessionsCLI/AgentSessionsCLI.csproj -f net10.0 --no-restore
    "$DOTNET_BIN" build ClaudeHookBridge/ClaudeHookBridge.csproj -c Release -f net10.0 --no-restore
    completed+=("Built MegaSchoen.Avalonia, AgentSessionsCLI (net10.0), and ClaudeHookBridge (Release, net10.0)")
fi

# 6. Summary
echo ""
echo "=== init summary ==="
if [ "${#completed[@]}" -gt 0 ]; then
    echo "Completed:"
    for item in "${completed[@]}"; do
        echo "  - $item"
    done
else
    echo "Completed: (none)"
fi

if [ "${#missing[@]}" -gt 0 ]; then
    echo "Missing prerequisites:"
    for item in "${missing[@]}"; do
        echo "  - $item"
    done
else
    echo "Missing prerequisites: (none)"
fi
