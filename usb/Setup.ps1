#Requires -Version 5.1
[CmdletBinding()]
param([switch]$InstallNetworkDrivers,[switch]$CommercialVantage,[switch]$UsePublishedPackage)
$ErrorActionPreference = 'Stop'
if ($InstallNetworkDrivers) {
    $root = Join-Path $PSScriptRoot 'Drivers'
    $files = @()
    if (Test-Path -LiteralPath $root -PathType Container) { $files = @(Get-ChildItem -LiteralPath $root -Recurse -Filter '*.inf' -File) }
    if (!$files.Count) { throw 'Add trusted extracted network drivers under Drivers first.' }
    $p = Start-Process "$env:SystemRoot\System32\pnputil.exe" -Verb RunAs -Wait -PassThru -ArgumentList "/add-driver `"$root\*.inf`" /subdirs /install"
    if ($p.ExitCode -eq 3010) { throw 'Restart and run Setup.ps1 again without -InstallNetworkDrivers.' }
    # 259 (ERROR_NO_MORE_ITEMS): packages were staged, but no device needed one or a newer driver is already in use.
    if ($p.ExitCode -eq 259) { Write-Warning 'PnPUtil staged the packages, but no device needed a new driver. Continuing.' }
    elseif ($p.ExitCode -ne 0) { throw "PnPUtil returned $($p.ExitCode)" }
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
    $checksum = Join-Path $PSScriptRoot 'WinKit-Setup.sha256'
    if (!(Test-Path -LiteralPath $installer) -or !(Test-Path -LiteralPath $checksum)) {
        throw 'Keep WinKit-Setup.exe and WinKit-Setup.sha256 in the same folder as Setup.ps1.'
    }
    $expected = (Get-Content -LiteralPath $checksum -Raw).Trim()
    if ((Get-FileHash -LiteralPath $installer).Hash -ne $expected) { throw 'Unexpected installer hash.' }
    $p = Start-Process $installer -ArgumentList '/VERYSILENT /NORESTART /SP-' -Wait -PassThru -Verb RunAs
    if ($p.ExitCode -ne 0) { throw "Setup returned $($p.ExitCode)" }
}
if ($CommercialVantage) {
    $manufacturer = (Get-CimInstance Win32_ComputerSystem).Manufacturer
    if ($manufacturer -notmatch 'Lenovo') { throw 'Commercial Vantage is only supported on Lenovo hardware.' }
    $folder = Join-Path $PSScriptRoot 'Lenovo'
    $items = @(Get-ChildItem -LiteralPath $folder -File -Recurse -Filter VantageInstaller.exe)
    if ($items.Count -ne 1) { throw 'Extract one approved Lenovo enterprise package under Lenovo.' }
    $item = $items[0]
    $sig = Get-AuthenticodeSignature -FilePath $item.FullName
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '(?i)(CN|O)="?Lenovo\b') {
        throw 'Could not verify Lenovo installer publisher. Check the package and certificate chain.'
    }
    $p = Start-Process -FilePath $item.FullName -WorkingDirectory $item.DirectoryName -Verb RunAs -Wait -PassThru -ArgumentList '-Vantage -SuHelper'
    if ($p.ExitCode -ne 0) { throw "VantageInstaller returned $($p.ExitCode)" }
    if (!(Test-Path "$env:ProgramW6432\Lenovo\SUHelper\suhelper.exe")) {
        throw 'Could not confirm SU Helper installation. Check Lenovo deployment logs.'
    }
}
Start-Process -FilePath $exe
