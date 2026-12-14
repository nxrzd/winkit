#Requires -Version 5.1
[CmdletBinding()]
param([switch]$InstallNetworkDrivers,[switch]$UsePublishedPackage)
$ErrorActionPreference = 'Stop'
if ($InstallNetworkDrivers) {
    $root = Join-Path $PSScriptRoot 'Drivers'
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -Filter '*.inf' -File)
    if (!$files.Count) { throw 'Add trusted extracted network drivers under Drivers first.' }
    $p = Start-Process "$env:SystemRoot\System32\pnputil.exe" -Verb RunAs -Wait -PassThru -ArgumentList "/add-driver `"$root\*.inf`" /subdirs /install"
    if ($p.ExitCode -eq 3010) { throw 'Restart and run Setup.ps1 again without -InstallNetworkDrivers.' }
    if ($p.ExitCode -ne 0) { throw "PnPUtil returned $($p.ExitCode)" }
}
if (!(Get-Command winget.exe -ErrorAction SilentlyContinue)) {
    try { Add-AppxPackage -RegisterByFamilyName -MainPackage Microsoft.DesktopAppInstaller_8wekyb3d8bbwe }
    catch { Write-Warning $_ }
}
$exe = Join-Path $env:ProgramW6432 'WinKit\WinKit.exe'
if ($UsePublishedPackage) {
    & winget.exe install --id nxrzd.WinKit -e --source winget --silent --accept-source-agreements --accept-package-agreements
    if ($LASTEXITCODE -ne 0) { throw "WinGet returned $LASTEXITCODE" }
} else {
    $installer = Join-Path $PSScriptRoot 'WinKit-Setup.exe'
    $expected = (Get-Content (Join-Path $PSScriptRoot 'WinKit-Setup.sha256') -Raw).Trim()
    if ((Get-FileHash $installer).Hash -ne $expected) { throw 'Unexpected installer hash.' }
    $p = Start-Process $installer -ArgumentList '/VERYSILENT /NORESTART /SP-' -Wait -PassThru -Verb RunAs
    if ($p.ExitCode -ne 0) { throw "Setup returned $($p.ExitCode)" }
}
Start-Process -FilePath $exe
