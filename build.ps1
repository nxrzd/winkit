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
# Usage reports go to the Worker in nxrzd/winkit-stats. Without this variable the build sends nothing.
$appArgs = @('publish','App/WinKit.csproj','-c','Release','-p:Platform=x64','-o','out/publish')
if ($env:WINKIT_TELEMETRY_ENDPOINT) { $appArgs += "-p:TelemetryEndpoint=$env:WINKIT_TELEMETRY_ENDPOINT" }
Invoke-Checked dotnet $appArgs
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
        Invoke-Checked "$target\worker\WinKit.Worker.exe" @('probe')
        # Hardware detection runs against the real device tree of the runner. The report must stay valid JSON.
        Invoke-Checked "$target\worker\WinKit.Worker.exe" @('detect')
        $hardware = (& "$target\worker\WinKit.Worker.exe" report) -join "`n" | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or $hardware.schema -ne 1) { throw 'Hardware report failed' }
        Write-Host "Hardware report: $(@($hardware.devices).Count) devices, $(@($hardware.graphics).Count) display adapter(s), platform '$($hardware.platform)'"
        $hardware.devices | Select-Object -First 12 | Format-Table -AutoSize | Out-String | Write-Host
        # --log must keep console output visible and mirror it to the per-process log the dashboard reads back.
        $console = Join-Path $PWD 'out\worker-console.txt'
        $logged = Start-Process "$target\worker\WinKit.Worker.exe" -ArgumentList 'test --log' -Wait -PassThru -NoNewWindow -RedirectStandardOutput $console
        if ($logged.ExitCode -ne 0) { throw "Logged worker returned $($logged.ExitCode)" }
        $workerLog = Join-Path $env:LOCALAPPDATA "WinKit\Logs\worker-$($logged.Id).log"
        foreach ($file in $console,$workerLog) {
            if (!(Select-String -LiteralPath $file -Pattern 'Selection tests passed' -Quiet)) { throw "Worker output missing from $file" }
        }
        # Start-Process keeps the expected non-zero code out of $LASTEXITCODE, which the CI shell exits with.
        $unknown = Start-Process "$target\worker\WinKit.Worker.exe" -ArgumentList 'not-a-mode' -Wait -PassThru -NoNewWindow
        if ($unknown.ExitCode -ne 64) { throw "Unknown mode returned $($unknown.ExitCode), expected 64" }
        Write-Host 'Silent install and installed worker verified'
        Get-ChildItem $target -Filter "*.pri" -Recurse | Select-Object -ExpandProperty FullName
        $start = Get-Date
        $gui = Start-Process "$target\WinKit.exe" -ArgumentList "--test-theme" -PassThru -WorkingDirectory "$env:SystemRoot"
        try {
            $ready = $false
            for ($i = 0; $i -lt 40; $i++) {
                Start-Sleep -Milliseconds 500
                $gui.Refresh()
                if ($gui.HasExited) { break }
                if ($gui.MainWindowHandle -ne 0 -and $gui.MainWindowTitle -like 'WinKit*' -and $gui.Responding) {
                    $ready = $true
                    break
                }
            }
            if ($ready) { Start-Sleep -Seconds 6; $gui.Refresh() }
            if (!$ready -or $gui.HasExited -or !$gui.Responding) {
                Start-Sleep -Seconds 2
                Get-WinEvent -FilterHashtable @{LogName='Application';StartTime=$start} -ErrorAction SilentlyContinue |
                    Where-Object Message -Match 'WinKit.exe' | Select-Object -First 4 -ExpandProperty Message | Write-Host
                Get-Content "$env:LOCALAPPDATA\WinKit\Logs\startup.log" -ErrorAction SilentlyContinue | Write-Host
                throw "Dashboard launch failed. Exit code $($gui.ExitCode)"
            }
            $trace = Get-Content "$env:LOCALAPPDATA\WinKit\Logs\startup.log"
            $trace | Write-Host
            if (!($trace -match "\[$($gui.Id)\] Dashboard loaded")) { throw 'Dashboard never loaded' }
            if (!($trace -match "\[$($gui.Id)\] Theme switch passed")) { throw 'Theme switch failed' }
            if (!($trace -match "\[$($gui.Id)\] Log scroll passed")) { throw 'Output box did not follow the newest line' }
            Write-Host "Responsive installed GUI: $($gui.MainWindowTitle)"
        } finally {
            if (!$gui.HasExited) {
                [void]$gui.CloseMainWindow()
                if (!$gui.WaitForExit(5000)) { $gui.Kill(); $gui.WaitForExit() }
            }
        }
    } finally {
        $remove = Start-Process "$target\unins000.exe" -Wait -PassThru -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
        if ($remove.ExitCode -ne 0 -or (Test-Path "$target\WinKit.exe")) { throw 'Uninstall check failed' }
    }
}
