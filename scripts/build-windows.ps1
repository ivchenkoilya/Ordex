$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
function Invoke-OrdexBuildStep([scriptblock] $Step) {
    & $Step
    if ($LASTEXITCODE -ne 0) { throw "Build step failed ($LASTEXITCODE)" }
}
Invoke-OrdexBuildStep { dotnet run --project desktop/Tests }
Invoke-OrdexBuildStep { dotnet publish desktop/Desktop -c Release -r win-x64 --self-contained true -o artifacts/windows -p:DebugType=None }
Invoke-OrdexBuildStep { python scripts/notices.py }
Invoke-OrdexBuildStep { python scripts/manifest.py }
$manifest = (Resolve-Path .\artifacts\uninstall.nsh).Path
Invoke-OrdexBuildStep { makensis /INPUTCHARSET UTF8 "/DORDEX_MANIFEST=$manifest" scripts\installer.nsi }
Get-FileHash artifacts/ORDEX-Desktop-Setup.exe
