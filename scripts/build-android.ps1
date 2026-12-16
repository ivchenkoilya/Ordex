$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
gradle -p mobile :app:testDebugUnitTest :app:assembleRelease
if ($LASTEXITCODE -ne 0) { throw 'Android build failed' }
New-Item -ItemType Directory -Force artifacts | Out-Null
if (-not $env:ORDEX_KEYSTORE -or -not $env:ORDEX_ALIAS) {
    throw 'Set ORDEX_KEYSTORE to your keystore path and ORDEX_ALIAS to your signing alias.'
}
$signer = Join-Path $env:ANDROID_HOME 'build-tools\35.0.0\apksigner.bat'
& $signer sign --ks $env:ORDEX_KEYSTORE --ks-key-alias $env:ORDEX_ALIAS --out artifacts/ORDEX-Mobile.apk mobile/app/build/outputs/apk/release/app-release-unsigned.apk
if ($LASTEXITCODE -ne 0) { throw 'Signing failed' }
& $signer verify --verbose artifacts/ORDEX-Mobile.apk
if ($LASTEXITCODE -ne 0) { throw 'Verification failed' }
Get-FileHash artifacts/ORDEX-Mobile.apk
