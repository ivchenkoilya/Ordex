$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Use an isolated Windows runner' }
Set-Location (Join-Path $PSScriptRoot '..')
$compiler = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'NSIS\makensis.exe'
if (-not (Test-Path $compiler)) {
    choco install nsis -y --no-progress
    if ($LASTEXITCODE -ne 0) { throw 'NSIS installation failed' }
}
python scripts/notices.py
if ($LASTEXITCODE -ne 0) { throw 'Notices failed' }
python scripts/manifest.py
if ($LASTEXITCODE -ne 0) { throw 'Manifest failed' }
$manifest = (Resolve-Path .\artifacts\uninstall.nsh).Path
& $compiler /INPUTCHARSET UTF8 "/DORDEX_MANIFEST=$manifest" scripts\installer.nsi
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed' }
$path = Join-Path $env:LOCALAPPDATA 'Programs\Ordex\Ordex.exe'
if (Test-Path $path) { throw 'Expected a clean runner' }
$setup = Start-Process .\artifacts\ORDEX-Desktop-Setup.exe -ArgumentList '/S' -PassThru
if (-not $setup.WaitForExit(120000) -or $setup.ExitCode -ne 0) { throw 'Setup failed' }
Start-Sleep -Seconds 6
$window = Get-Process -Name Ordex | Where-Object { $_.Path -eq $path }
if (-not $window) { throw 'Installed process missing' }
if ((Get-FileHash $path).Hash -ne (Get-FileHash .\artifacts\windows\Ordex.exe).Hash) { throw 'Installed app differs' }
$window | Stop-Process
Get-FileHash .\artifacts\ORDEX-Desktop-Setup.exe
