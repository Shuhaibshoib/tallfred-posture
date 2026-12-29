; Per-user installer: no admin rights, no services, nothing outside the user's own profile.
Unicode true
!include "MUI2.nsh"
Name "Tallfred"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\Tallfred"
RequestExecutionLevel user
SetCompressor /SOLID lzma
!define MUI_ICON "${SRC}\Assets\tallfred.ico"
!define MUI_UNICON "${SRC}\Assets\tallfred.ico"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Tallfred"
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "Tallfred"
VIAddVersionKey FileDescription "Tallfred setup"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey LegalCopyright ""
!define MUI_FINISHPAGE_RUN "$INSTDIR\Tallfred.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open Tallfred"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; Asks a running Tallfred to save and close, then waits until its file is free, for up to 15 seconds.
!macro CloseTallfred
  !define ID ${__LINE__}
  IfFileExists "$INSTDIR\Tallfred.exe" 0 closed_${ID}
  ExecWait '"$INSTDIR\Tallfred.exe" --quit'
  StrCpy $0 0
  wait_${ID}:
    Sleep 300
    ClearErrors
    FileOpen $1 "$INSTDIR\Tallfred.exe" a
    IfErrors 0 free_${ID}
    IntOp $0 $0 + 1
    IntCmp $0 50 closed_${ID} wait_${ID} closed_${ID}
  free_${ID}:
    FileClose $1
    Sleep 300
  closed_${ID}:
  !undef ID
!macroend

Section
  !insertmacro CloseTallfred
  SetOutPath "$INSTDIR"
  File /r "${SRC}\*.*"
  ; Installed by 1.1.0 and earlier, no longer used
  Delete "$INSTDIR\Microsoft.WindowsAppRuntime.Bootstrap.Net.dll"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Tallfred.lnk" "$INSTDIR\Tallfred.exe"
  CreateShortcut "$DESKTOP\Tallfred.lnk" "$INSTDIR\Tallfred.exe"
  WriteRegStr HKCU "${KEY}" DisplayName "Tallfred"
  WriteRegStr HKCU "${KEY}" Publisher "Tallfred contributors"
  WriteRegStr HKCU "${KEY}" DisplayVersion "${VERSION}"
  WriteRegStr HKCU "${KEY}" DisplayIcon "$INSTDIR\Tallfred.exe"
  WriteRegStr HKCU "${KEY}" InstallLocation "$INSTDIR"
  WriteRegStr HKCU "${KEY}" UninstallString '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${KEY}" QuietUninstallString '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${KEY}" EstimatedSize ${KB}
  WriteRegDWORD HKCU "${KEY}" NoModify 1
  WriteRegDWORD HKCU "${KEY}" NoRepair 1
SectionEnd

Section Uninstall
  !insertmacro CloseTallfred
  ; Only the files Tallfred installed, by name. Beads and settings in %APPDATA%\Tallfred are left alone.
  !include "${LIST}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Tallfred.lnk"
  Delete "$DESKTOP\Tallfred.lnk"
  DeleteRegKey HKCU "${KEY}"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Tallfred"
SectionEnd
