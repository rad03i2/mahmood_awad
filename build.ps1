$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet test StoreDebt.Tests/StoreDebt.Tests.csproj -c Release --logger "console;verbosity=normal"
if ($LASTEXITCODE) { throw 'Verification failed' }
$out = Join-Path $PSScriptRoot 'Release_App'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish StoreDebt.Desktop/StoreDebt.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o $out
if ($LASTEXITCODE) { throw 'Publish failed' }
$exe = Join-Path $out 'دفتر_ديون_المحل.exe'
if (!(Test-Path $exe) -or @(Get-ChildItem $out).Count -ne 1) { throw 'Unexpected release layout' }
$smoke = Start-Process $exe -ArgumentList '--smoke' -PassThru -WorkingDirectory $PSScriptRoot
if (!$smoke.WaitForExit(90000)) { $smoke.Kill(); throw 'Smoke test timed out' }
if ($smoke.ExitCode -ne 0) {
    if (Test-Path 'smoke-failure.txt') { Get-Content 'smoke-failure.txt' }
    throw 'Smoke test failed'
}
if (!(Test-Path "verification/startup-timing.txt")) { throw "Startup timing missing" }
Write-Host "Startup timing: $(Get-Content verification/startup-timing.txt -Raw)"
Write-Host "Windows EXE smoke passed. Bytes $((Get-Item $exe).Length) SHA256 $((Get-FileHash $exe).Hash)"
