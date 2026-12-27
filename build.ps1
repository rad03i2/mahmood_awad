$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet test StoreDebt.Tests/StoreDebt.Tests.csproj -c Release
if ($LASTEXITCODE) { throw 'Verification failed' }
