#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }

BeforeAll {
    . "$PSScriptRoot/../scripts/Find-VisualStudioMSBuild.ps1"

    # A vswhere stand-in: a script that behaves like a machine with only VS 17 installed, so it
    # reports a VS 2022 MSBuild unless the caller restricts -version to a range that excludes 17.
    function New-FakeVswhere([string]$Directory, [string[]]$InstalledMajorVersions) {
        $installed = ($InstalledMajorVersions | ForEach-Object { "'$_'" }) -join ','
        $path = Join-Path $Directory 'fake-vswhere.ps1'
        Set-Content -LiteralPath $path -Value @"
`$majors = @($installed)
`$range = ''
for (`$i = 0; `$i -lt `$args.Count; `$i++) { if (`$args[`$i] -eq '-version') { `$range = `$args[`$i + 1] } }
foreach (`$major in `$majors) {
    if ((`$range -eq '') -or (`$range -match "^\[`$major\.0,") ) { "C:\VS`$major\MSBuild\Current\Bin\MSBuild.exe" }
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
