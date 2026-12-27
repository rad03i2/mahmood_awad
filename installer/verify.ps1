# Run only on an isolated, disposable Windows runner. Never use a real ledger.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_OS -ne 'Windows') { throw 'CI-only installer test' }
Set-Location (Split-Path $PSScriptRoot -Parent)
$setup = (Resolve-Path 'Installer_Output/StoreDebt-Setup-x64.exe').Path
$app = Join-Path $env:ProgramFiles 'StoreDebt Desktop'
$exe = Join-Path $app 'دفتر_ديون_المحل.exe'
$uninstall = Join-Path $app 'unins000.exe'
$run = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run'
$uninstallKey = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{0A03A1A8-A917-4A8F-8D38-607E59A6E24F}_is1'
$data = @((Join-Path $env:LOCALAPPDATA 'StoreDebt.Desktop'),(Join-Path $env:LOCALAPPDATA 'StoreDebt'))
foreach ($folder in @($data)+@($app)) {
    if (Test-Path -LiteralPath $folder) { throw "Expected fresh runner: $folder already exists" }
}
function Invoke-BoundedInstaller {
    param([string] $File, [string[]] $Arguments, [string] $Phase)
    $log = Join-Path $env:RUNNER_TEMP "StoreDebt-$Phase.log"
    Write-Host "Starting $Phase"
    $p = Start-Process -FilePath $File -ArgumentList ($Arguments+@("/LOG=`"$log`"")) -PassThru
    if (!$p.WaitForExit(120000)) {
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 70 }
        # Disposable CI runner only, no real user data.
        & taskkill.exe /PID $p.Id /T /F | Out-Host
        throw "$Phase timed out"
    }
    if ($p.ExitCode) {
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 70 }
        throw "$Phase failed: $($p.ExitCode)"
    }
    Write-Host "$Phase completed"
}
function Invoke-TestSetup {
    Invoke-BoundedInstaller -File $setup -Arguments @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-') -Phase 'setup'
}
function Assert-Installation {
    if (!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath $uninstall)) { throw 'Installed files missing' }
    if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath 'Release_App/دفتر_ديون_المحل.exe').Hash) { throw 'Installed executable differs' }
    if ((Get-ItemPropertyValue -Path $run -Name 'StoreDebtDesktop') -ne ('"'+$exe+'" --startup')) { throw 'Startup registration incorrect' }
    $version = ([xml](Get-Content -Raw 'StoreDebt.Desktop/StoreDebt.Desktop.csproj')).Project.PropertyGroup.Version
    if ((Get-ItemPropertyValue -LiteralPath $uninstallKey -Name DisplayVersion) -ne $version) { throw 'Windows uninstall registration missing or wrong version' }
    foreach ($shortcut in @(
        (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'دفتر ديون المحل.lnk'),
        (Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'دفتر ديون المحل.lnk')
    )) {
        if (!(Test-Path -LiteralPath $shortcut)) { throw "Missing shortcut: $shortcut" }
    }
}
foreach ($folder in $data) {
    New-Item -ItemType Directory -Path (Join-Path $folder 'Backups') -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $folder 'storedebt.db') 'synthetic database sentinel'
    Set-Content -LiteralPath (Join-Path $folder 'Backups/marker.sdbak') 'synthetic backup sentinel'
}
$pinMarker = Join-Path $data[0] 'total-debt-pin.bin'
Set-Content -LiteralPath $pinMarker 'synthetic PIN verifier sentinel'
$volumeMarker = Join-Path $data[0] 'one-time-volume-1.2.4.done'
Set-Content -LiteralPath $volumeMarker 'synthetic one-time marker'
function Assert-Data {
    if ((Get-Content -LiteralPath $volumeMarker -Raw).Trim() -ne 'synthetic one-time marker') { throw 'One-time volume marker was modified' }
    if ((Get-Content -LiteralPath $pinMarker -Raw).Trim() -ne 'synthetic PIN verifier sentinel') { throw 'Local PIN verifier was modified' }
    foreach ($folder in $data) {
        if ((Get-Content -LiteralPath (Join-Path $folder 'storedebt.db') -Raw).Trim() -ne 'synthetic database sentinel') { throw 'Ledger was modified' }
        if ((Get-Content -LiteralPath (Join-Path $folder 'Backups/marker.sdbak') -Raw).Trim() -ne 'synthetic backup sentinel') { throw 'Backup was modified' }
    }
}
Invoke-TestSetup
Assert-Installation
Assert-Data
Write-Host 'Starting installed app smoke'
$p = Start-Process -FilePath $exe -ArgumentList '--smoke' -WorkingDirectory (Get-Location).Path -PassThru
if (!$p.WaitForExit(90000)) { $p.Kill(); throw 'Installed app smoke timed out' }
if ($p.ExitCode) {
    if (Test-Path 'smoke-failure.txt') { Get-Content 'smoke-failure.txt' }
    throw 'Installed app smoke failed'
}
Write-Host "Installed startup timing: $(Get-Content verification/startup-timing.txt -Raw)"
Write-Host 'Installed app smoke completed'
Invoke-TestSetup
Assert-Installation
Assert-Data
Invoke-BoundedInstaller -File $uninstall -Arguments @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -Phase 'uninstall'
if (Test-Path -LiteralPath $exe) { throw 'Uninstall left executable installed' }
if (Get-ItemProperty -Path $run -Name StoreDebtDesktop -ErrorAction SilentlyContinue) { throw 'Startup entry was not removed' }
if (Test-Path -LiteralPath $uninstallKey) { throw 'Uninstall registration remains' }
Assert-Data
Write-Host 'Installer verification passed: installed EXE and shortcuts, startup registration, installed app smoke, reinstall/uninstall and both ledger/backup sentinels'
