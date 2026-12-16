Unicode True
RequestExecutionLevel user
Name "ORDEX 1.0.0 • NEXUS EDITION"
OutFile "../artifacts/ORDEX-Desktop-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\Ordex"
Icon "../desktop/Desktop/ordex.ico"
SetCompressor lzma
VIProductVersion "1.0.0.0"
VIAddVersionKey "ProductName" "ORDEX"
VIAddVersionKey "FileDescription" "ORDEX Desktop Setup"
VIAddVersionKey "FileVersion" "1.0.0"
VIAddVersionKey "LegalCopyright" "ORDEX"
Page instfiles
UninstPage uninstConfirm
UninstPage instfiles
Section
 SetOutPath "$INSTDIR"
 File /r "..\artifacts\windows\*"
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 CreateShortcut "$SMPROGRAMS\ORDEX.lnk" "$INSTDIR\Ordex.exe"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Ordex" "DisplayName" "ORDEX Desktop"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Ordex" "DisplayVersion" "1.0.0"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Ordex" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 Exec '"$INSTDIR\Ordex.exe"'
SectionEnd
Section "Uninstall"
 Delete "$SMPROGRAMS\ORDEX.lnk"
 DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Ordex"
 DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "ORDEX"
 !ifdef ORDEX_MANIFEST
  !include "${ORDEX_MANIFEST}"
 !else
  !include "../artifacts/uninstall.nsh"
 !endif
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
SectionEnd
