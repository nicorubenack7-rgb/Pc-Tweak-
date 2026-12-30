Unicode true
Name "itsNico Utility 1.0"
Caption "itsNico Utility 1.0 Installer"
OutFile "${SETUP_FILE}"
InstallDir "$LOCALAPPDATA\Programs\itsNico"
InstallDirRegKey HKCU "Software\itsNico\Utility" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "itsNico  ·  Utility 1.0"
VIProductVersion "1.0.0.0"
VIAddVersionKey /LANG=1031 "ProductName" "itsNico Utility"
VIAddVersionKey /LANG=1031 "FileDescription" "itsNico Utility 1.0 Installer"
VIAddVersionKey /LANG=1031 "FileVersion" "1.0.0.0"
VIAddVersionKey /LANG=1031 "LegalCopyright" "itsNico"

!include "MUI2.nsh"
!include "FileFunc.nsh"

!define MUI_ICON "${SETUP_ICON}"
!define MUI_UNICON "${SETUP_ICON}"
!define MUI_BGCOLOR "ECF7FF"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "${HEADER_ART}"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${SIDEBAR_ART}"
!define MUI_ABORTWARNING

!define MUI_WELCOMEPAGE_TITLE "Willkommen bei itsNico"
!define MUI_WELCOMEPAGE_TEXT "Dieser Assistent installiert Utility 1.0 für dein Windows-Konto.$\r$\n$\r$\nDu kannst den Installationsordner auswählen und am Ende eine Desktop-Verknüpfung erstellen."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "itsNico ist installiert"
!define MUI_FINISHPAGE_TEXT "Du kannst Utility 1.0 jetzt öffnen oder später über das Startmenü starten."
!define MUI_FINISHPAGE_RUN "$INSTDIR\itsNico.exe"
!define MUI_FINISHPAGE_RUN_TEXT "itsNico jetzt öffnen"
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Desktop-Verknüpfung erstellen"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION MakeDesktopShortcut
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "German"

Var SandboxTest

Function .onInit
  SetShellVarContext current
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/SandboxTest" $R1
  IfErrors +2 0
  StrCpy $SandboxTest "1"
FunctionEnd

Function MakeDesktopShortcut
  CreateShortcut "$DESKTOP\itsNico Utility.lnk" "$INSTDIR\itsNico.exe"
FunctionEnd

Section
  SetOutPath "$INSTDIR"
  File /oname=itsNico.exe "${APP_FILE}"
!ifndef UPDATE_ACTIVATION_ENDPOINT
  SetOverwrite off
!endif
  File /oname=Lizenzserver.txt "${ACTIVATION_ENDPOINT_FILE}"
  SetOverwrite on
  WriteUninstaller "$INSTDIR\Deinstallieren.exe"
  StrCmp $SandboxTest "1" done
  WriteRegStr HKCU "Software\itsNico\Utility" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "DisplayName" "itsNico Utility 1.0"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "DisplayVersion" "1.0"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "Publisher" "itsNico"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "DisplayIcon" "$INSTDIR\itsNico.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "UninstallString" '$\"$INSTDIR\Deinstallieren.exe$\"'
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility" "NoRepair" 1
  CreateShortcut "$SMPROGRAMS\itsNico Utility.lnk" "$INSTDIR\itsNico.exe"
done:
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  ReadRegStr $0 HKCU "Software\itsNico\Utility" "InstallDir"
  StrCmp $0 $INSTDIR 0 files
  Delete "$DESKTOP\itsNico Utility.lnk"
  Delete "$SMPROGRAMS\itsNico Utility.lnk"
  DeleteRegKey HKCU "Software\itsNico\Utility"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\itsNicoUtility"
files:
  Delete "$INSTDIR\itsNico.exe"
  Delete "$INSTDIR\Lizenzserver.txt"
  Delete "$INSTDIR\Deinstallieren.exe"
  RMDir "$INSTDIR"
SectionEnd
