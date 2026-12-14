#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path out) { Remove-Item out -Force -Recurse }
New-Item out/delivery -ItemType Directory -Force | Out-Null
function Invoke-Checked {
    param([string]$Tool,[string[]]$Arguments)
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Tool returned $LASTEXITCODE" }
}
Invoke-Checked dotnet @('publish','App/WinKit.csproj','-c','Release','-p:Platform=x64','-o','out/publish')
Invoke-Checked dotnet @('publish','Worker/Worker.csproj','-c','Release','-o','out/publish/worker')
Invoke-Checked .\out\publish\worker\WinKit.Worker.exe @('test')
$errorsFound = $null
[void][System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path usb/Setup.ps1).Path,[ref]$null,[ref]$errorsFound)
if ($errorsFound) { throw ($errorsFound | Out-String) }
Invoke-Checked (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe') @('setup.iss')
Copy-Item usb/Setup.ps1 out/delivery/
(Get-FileHash out/delivery/WinKit-Setup.exe).Hash | Set-Content out/delivery/WinKit-Setup.sha256 -Encoding ascii

# Exercise the real silent installer only on an ephemeral hosted Windows runner.
if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
    $target = Join-Path $env:ProgramFiles 'WinKit'
    if (Test-Path $target) { throw 'Smoke test requires clean runner.' }
    $setup = Start-Process .\out\delivery\WinKit-Setup.exe -Wait -PassThru -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-'
    if ($setup.ExitCode -ne 0) { throw "Setup failed: $($setup.ExitCode)" }
    try {
        if (!(Test-Path "$target\WinKit.exe")) { throw 'Missing installed GUI' }
        Invoke-Checked "$target\worker\WinKit.Worker.exe" @('test')
        Write-Host 'Silent install and installed worker verified'
    } finally {
        $remove = Start-Process "$target\unins000.exe" -Wait -PassThru -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
        if ($remove.ExitCode -ne 0 -or (Test-Path "$target\WinKit.exe")) { throw 'Uninstall check failed' }
    }
}
