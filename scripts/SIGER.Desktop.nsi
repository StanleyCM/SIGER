Unicode true
Name "SIGER Desktop"
OutFile "${SETUP_OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\SIGER Desktop"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "SIGER Desktop ${PRODUCT_VERSION}"
VIProductVersion "${PRODUCT_VERSION}.0"
VIAddVersionKey /LANG=1034 "ProductName" "SIGER Desktop"
VIAddVersionKey /LANG=1034 "CompanyName" "SIGER"
VIAddVersionKey /LANG=1034 "FileDescription" "Instalador de SIGER Desktop"
VIAddVersionKey /LANG=1034 "FileVersion" "${PRODUCT_VERSION}"
VIAddVersionKey /LANG=1034 "ProductVersion" "${PRODUCT_VERSION}"
VIAddVersionKey /LANG=1034 "LegalCopyright" "SIGER"

!include "MUI2.nsh"
!include "nsDialogs.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "WinMessages.nsh"
!include "${PUBLISH_MANIFEST}"

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\SIGER.Desktop"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\SIGER.Desktop.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED

Var ApiChoice
Var KeepRadio
Var NativeRadio
Var DockerRadio

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
Page custom ApiPageCreate ApiPageLeave
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Spanish"

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "SIGER Desktop requiere Windows 10 o posterior y compatibilidad x64." /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
  SetShellVarContext current
  StrCpy $ApiChoice "keep"
FunctionEnd

Function ApiPageCreate
  !insertmacro MUI_HEADER_TEXT "Conexión con SIGER.API" "Selecciona la configuración que utilizará Desktop."
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}
  ${NSD_CreateRadioButton} 0 12u 100% 13u "Conservar la configuración actual (API nativa por defecto)"
  Pop $KeepRadio
  ${NSD_CreateRadioButton} 0 35u 100% 13u "Usar la API nativa local (http://localhost:5179)"
  Pop $NativeRadio
  ${NSD_CreateRadioButton} 0 58u 100% 13u "Usar Docker Compose local (https://localhost:8443)"
  Pop $DockerRadio
  ${NSD_CreateLabel} 0 82u 100% 34u "La dirección se guarda en SIGER_API_BASE_URL para este usuario. Para un puerto o servidor diferente, configura esa variable en Windows."
  Pop $0
  ${If} $ApiChoice == "native"
    ${NSD_Check} $NativeRadio
  ${ElseIf} $ApiChoice == "docker"
    ${NSD_Check} $DockerRadio
  ${Else}
    ${NSD_Check} $KeepRadio
  ${EndIf}
  nsDialogs::Show
FunctionEnd

Function ApiPageLeave
  StrCpy $ApiChoice "keep"
  ${NSD_GetState} $NativeRadio $0
  ${NSD_GetState} $DockerRadio $1
  ${If} $0 == ${BST_CHECKED}
    StrCpy $ApiChoice "native"
  ${ElseIf} $1 == ${BST_CHECKED}
    StrCpy $ApiChoice "docker"
  ${EndIf}
FunctionEnd

Section "SIGER Desktop"
  !insertmacro InstallPublishedFiles
  SetOutPath "$INSTDIR"
  CreateShortcut "$SMPROGRAMS\SIGER Desktop.lnk" "$INSTDIR\SIGER.Desktop.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "SIGER Desktop"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\SIGER.Desktop.exe,0"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "SIGER"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" "$\"$INSTDIR\Uninstall.exe$\""
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" "$\"$INSTDIR\Uninstall.exe$\" /S"
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" ${ESTIMATED_SIZE}
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1

  ${If} $ApiChoice != "keep"
    StrCpy $0 "http://localhost:5179"
    ${If} $ApiChoice == "docker"
      StrCpy $0 "https://localhost:8443"
    ${EndIf}
    WriteRegStr HKCU "Environment" "SIGER_API_BASE_URL" "$0"
    System::Call 'kernel32::SetEnvironmentVariableW(w "SIGER_API_BASE_URL", w r0) i'
    Pop $1
    SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=2000
  ${EndIf}
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  !insertmacro RemovePublishedFiles
  Delete "$SMPROGRAMS\SIGER Desktop.lnk"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
