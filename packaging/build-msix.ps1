# Builds out\EngHelperAV.msix. The package is not signed: Windows installs it only after signing.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$layout = Join-Path $root 'out\layout'
$package = Join-Path $root 'out\EngHelperAV.msix'

if (Test-Path $layout) { Remove-Item $layout -Recurse }
dotnet publish "$root\src\EngHelper.App" -c Release -r win-x64 --self-contained -o $layout
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

Copy-Item "$PSScriptRoot\AppxManifest.xml" $layout
Copy-Item "$PSScriptRoot\Assets" $layout -Recurse

$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $makeappx) { throw 'Windows SDK is not installed: makeappx.exe was not found' }

& $makeappx.FullName pack /d $layout /p $package /o
if ($LASTEXITCODE) { throw 'makeappx failed' }
