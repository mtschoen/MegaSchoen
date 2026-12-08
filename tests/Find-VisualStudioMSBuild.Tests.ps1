#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }

BeforeAll {
    . "$PSScriptRoot/../scripts/Find-VisualStudioMSBuild.ps1"

    # A vswhere stand-in: report the requested installed versions only for the exact supported range.
    function New-FakeVswhere([string]$Directory, [string[]]$InstalledMajorVersions) {
        $installed = ($InstalledMajorVersions | ForEach-Object { "'$_'" }) -join ','
        $path = Join-Path $Directory 'fake-vswhere.ps1'
        Set-Content -LiteralPath $path -Value @"
`$majors = @($installed)
`$range = ''
for (`$i = 0; `$i -lt `$args.Count; `$i++) { if (`$args[`$i] -eq '-version') { `$range = `$args[`$i + 1] } }
if (`$range -ne '[18.0,19.0)') { throw "Unexpected vswhere -version argument: `$range" }
foreach (`$major in `$majors) {
    if (`$major -eq '18') { "C:\VS`$major\MSBuild\Current\Bin\MSBuild.exe" }
}
"@
        return $path
    }
}

Describe 'Find-VisualStudioMSBuild' {
    It 'rejects a Visual Studio 17-only install with the prerequisite message' {
        $vswhere = New-FakeVswhere $TestDrive @('17')
        { Find-VisualStudioMSBuild -VswherePath $vswhere } | Should -Throw '*Visual Studio 18*'
    }

    It 'returns the MSBuild of Visual Studio 18 when both 17 and 18 are installed' {
        $vswhere = New-FakeVswhere $TestDrive @('17', '18')
        Find-VisualStudioMSBuild -VswherePath $vswhere | Should -BeLike 'C:\VS18\*'
    }
}
