# Locates MSBuild.exe for the one Visual Studio major version this solution can build with.
#
# VS 18 (Visual Studio 2026) ships the v145 native toolset and the .NET 10 SDK; VS 2022 (17.x)
# has neither, so its MSBuild must never be selected. vswhere's -version takes an interval:
# "[" and "]" are inclusive, "(" and ")" exclusive, so "[18.0,19.0)" matches only 18.x.
# https://github.com/microsoft/vswhere/wiki/Versions
function Find-VisualStudioMSBuild {
    param(
        [string]$VswherePath = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    )

    $msbuild = & $VswherePath -latest -prerelease -products * -version '[18.0,19.0)' -requires Microsoft.Component.MSBuild `
        -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
    if (-not $msbuild) {
        throw "Visual Studio 18 (2026) with the MSBuild component was not found. This solution needs its v145 native toolset and .NET 10 SDK; Visual Studio 2022 cannot build it."
    }
    return $msbuild
}
