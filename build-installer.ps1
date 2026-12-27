$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content -Raw 'StoreDebt.Desktop/StoreDebt.Desktop.csproj')).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid app release version' }
$paths = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)
$iscc = $paths | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (!$iscc) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $iscc = $command.Source }
}
if (!$iscc) { throw 'Inno Setup 6 is required' }
if (!(Test-Path -LiteralPath 'Release_App/دفتر_ديون_المحل.exe')) { throw 'Run build.ps1 first' }
& $iscc "/DAppVersion=$version" 'installer/StoreDebt.iss'
if ($LASTEXITCODE) { throw 'Installer compilation failed' }
$setup = 'Installer_Output/StoreDebt-Setup-x64.exe'
if (!(Test-Path -LiteralPath $setup)) { throw 'Installer executable missing' }
Write-Host "Installer $version SHA256 $((Get-FileHash -LiteralPath $setup).Hash)"
