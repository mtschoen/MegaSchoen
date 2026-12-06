<#
.SYNOPSIS
    Restores a MegaSchoen checkout to a working state after a fresh clone or `git clean -ffxd`.

.PARAMETER Build
    Also run a Debug build of MegaSchoen.sln after restoring packages.
#>
[CmdletBinding()]
param(
    [switch]$Build
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$completed = [System.Collections.Generic.List[string]]::new()
$missing = [System.Collections.Generic.List[string]]::new()

function Find-Vs18MsBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere -PathType Leaf)) {
        return $null
    }
    $path = & $vswhere -latest -prerelease -version '[18.0,19.0)' -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\amd64\MSBuild.exe' 2>$null |
        Select-Object -First 1
    if ($path -and (Test-Path -LiteralPath $path -PathType Leaf)) {
        return $path
    }
    return $null
}

Push-Location -LiteralPath $repoRoot
try {
    # 1. Prerequisite check (report only; never install)
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    $dotnet = $null
    $dotnetVersion = ''
    if ($dotnetCommand) {
        try {
            $dotnetVersion = (& $dotnetCommand.Source --version 2>$null | Out-String).Trim()
            if ($LASTEXITCODE -eq 0 -and $dotnetVersion -match '^(\d+)\.' -and [int]$Matches[1] -ge 10) {
                $dotnet = $dotnetCommand
            }
        } catch {
            $dotnetVersion = ''
        }
    }
    if ($dotnet) {
        Write-Host "[ok] dotnet $dotnetVersion"
    } else {
        Write-Host "[missing] dotnet (.NET 10 SDK or newer required)"
        $missing.Add('dotnet (.NET 10 SDK or newer)')
    }

    $msbuild = Find-Vs18MsBuild
    if ($msbuild) {
        Write-Host "[ok] MSBuild ($msbuild)"
    } else {
        Write-Host "[missing] Visual Studio 18 64-bit MSBuild (required for MegaSchoen.sln native C++ and MAUI)"
        $missing.Add('Visual Studio 18 MSBuild (v145 C++ + .NET 10 MAUI workloads)')
    }

    $aislop = Get-Command aislop -ErrorAction SilentlyContinue
    if ($aislop) {
        $aislopVersion = (& $aislop.Source --version 2>$null | Out-String).Trim()
        Write-Host "[ok] aislop $aislopVersion"
    } else {
        Write-Host "[missing] aislop (optional for local scan/hook docs; see AGENTS.md to install the pinned fork)"
        $missing.Add('aislop (pinned fork)')
    }

    # 2. Package restore
    if ($msbuild) {
        Write-Host "Restoring MegaSchoen.sln via MSBuild..."
        & $msbuild MegaSchoen.sln -t:Restore -nologo -v:minimal
        if ($LASTEXITCODE -ne 0) {
            throw "MSBuild restore failed ($LASTEXITCODE)"
        }
        $completed.Add('Restored NuGet packages (MegaSchoen.sln via MSBuild)')
    } elseif ($dotnet) {
        Write-Host "MSBuild unavailable; restoring managed cross-platform projects via dotnet..."
        $projects = @(
            'Claude.Core.Tests/Claude.Core.Tests.csproj',
            'DisplayManager.Core.Tests/DisplayManager.Core.Tests.csproj',
            'MegaSchoen.Avalonia/MegaSchoen.Avalonia.csproj',
            'MegaSchoen.Avalonia.Tests/MegaSchoen.Avalonia.Tests.csproj',
            'AgentSessionsCLI/AgentSessionsCLI.csproj',
            'ClaudeHookBridge/ClaudeHookBridge.csproj'
        )
        foreach ($proj in $projects) {
            & $dotnet.Source restore $proj --nologo -v minimal
            if ($LASTEXITCODE -ne 0) {
                throw "dotnet restore $proj failed ($LASTEXITCODE)"
            }
        }
        $completed.Add('Restored NuGet packages (managed projects via dotnet)')
    } else {
        Write-Host "Skipping package restore (neither MSBuild nor dotnet is available)."
    }

    # 3. Regenerate aislop agent docs (.claude/AISLOP.md, .claude/CLAUDE.md)
    if ($aislop) {
        Write-Host "Running aislop hook install claude --project..."
        & $aislop.Source hook install claude --project
        if ($LASTEXITCODE -ne 0) {
            throw "aislop hook install failed ($LASTEXITCODE)"
        }
        $completed.Add('Regenerated .claude/AISLOP.md and .claude/CLAUDE.md via aislop')

        # 4. Settings line-ending normalization guard (scoped strictly to .claude/settings.json)
        $git = Get-Command git -ErrorAction SilentlyContinue
        if ($git) {
            & $git.Source diff --quiet -- .claude/settings.json
            $unstagedClean = ($LASTEXITCODE -eq 0)
            & $git.Source diff --cached --quiet -- .claude/settings.json
            $stagedClean = ($LASTEXITCODE -eq 0)
            $porcelain = (& $git.Source status --porcelain -- .claude/settings.json | Out-String).Trim()
            if ($unstagedClean -and $stagedClean -and -not [string]::IsNullOrEmpty($porcelain)) {
                & $git.Source checkout -- .claude/settings.json
                if ($LASTEXITCODE -eq 0) {
                    $completed.Add('Restored line-ending-only diff on .claude/settings.json')
                }
            }
        }
    } else {
        Write-Host "Skipping aislop hook install (aislop not on PATH)."
    }

    # 5. Optional build
    if ($Build) {
        if ($msbuild) {
            Write-Host "Building MegaSchoen.sln (Debug)..."
            & $msbuild MegaSchoen.sln -p:Configuration=Debug -nologo -v:minimal -m
            if ($LASTEXITCODE -ne 0) {
                throw "MSBuild Debug build failed ($LASTEXITCODE)"
            }
            $completed.Add('Built MegaSchoen.sln (Debug)')
        } else {
            throw "Cannot run -Build without Visual Studio 18 MSBuild."
        }
    }

    # 6. Summary
    Write-Host ""
    Write-Host "=== init summary ==="
    if ($completed.Count -gt 0) {
        Write-Host "Completed:"
        foreach ($item in $completed) { Write-Host "  - $item" }
    } else {
        Write-Host "Completed: (none)"
    }
    if ($missing.Count -gt 0) {
        Write-Host "Missing prerequisites:"
        foreach ($item in $missing) { Write-Host "  - $item" }
    } else {
        Write-Host "Missing prerequisites: (none)"
    }
} finally {
    Pop-Location
}
