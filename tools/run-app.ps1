# Launch the FXPA trader's window on Windows.
#   .\tools\run-app.ps1            build if needed, then run
#   .\tools\run-app.ps1 -Clean     full rebuild first (use after building from WSL)
#   .\tools\run-app.ps1 -NoBuild   run the last build as is (the missing-data-file check)
#   .\tools\run-app.ps1 -Debug     run the Debug build instead of Release
param([switch]$Clean, [switch]$NoBuild, [switch]$Debug)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)

# Program Files holds only the .NET 8 runtime; the .NET 10 SDK comes from scoop.
$dotnet = "$env:USERPROFILE\scoop\apps\dotnet10-sdk\current\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$ver = & $dotnet --version
if (-not $ver.StartsWith('10.')) { throw "Need the .NET 10 SDK, found '$ver'. Install it with: scoop install dotnet10-sdk" }

Write-Host "commit: $(git log -1 --oneline)"
$config = if ($Debug) { 'Debug' } else { 'Release' }
if ($Clean) { & $dotnet build Fxpa.sln -c $config --no-incremental; if ($LASTEXITCODE) { exit $LASTEXITCODE } }

$runArgs = @('run', '-c', $config, '--project', 'src\Fxpa.App')
if ($NoBuild -or $Clean) { $runArgs += '--no-build' }
& $dotnet @runArgs -- --interactive
