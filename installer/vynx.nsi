Unicode true
ManifestDPIAware true

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "StrFunc.nsh"
!include "WinMessages.nsh"
${StrStr}
${UnStrRep}

!ifndef AppVersion
  !define AppVersion "0.7.0"
!endif

!define AppName "Vynx Suite"
!define AppPublisher "Thang2023xd"
!define AppId "{7D2C904B-29E7-4E4D-94E6-BA00D5B28F16}"
!define RepoRoot ".."

Name "${AppName}"
Caption "${AppName} Setup"
OutFile "${RepoRoot}\dist\setup.exe"
InstallDir "$LOCALAPPDATA\Programs\Vynx"
InstallDirRegKey HKCU "Software\VynxSuite" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID zlib

VIProductVersion "${AppVersion}.0"
VIAddVersionKey "ProductName" "${AppName}"
VIAddVersionKey "ProductVersion" "${AppVersion}"
VIAddVersionKey "CompanyName" "${AppPublisher}"
VIAddVersionKey "FileDescription" "${AppName} Setup"

!define MUI_ICON "${RepoRoot}\assets\vynx.ico"
!define MUI_UNICON "${RepoRoot}\assets\vynx.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\vynx.exe"
!define MUI_FINISHPAGE_RUN_PARAMETERS "--help"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "${RepoRoot}\LICENSE"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Section "Vynx Suite (required)" SecMain
  SectionIn RO
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File "${RepoRoot}\dist\vynx.exe"
  File "${RepoRoot}\dist\vix.exe"
  SetOutPath "$INSTDIR\internal"
  File /r "${RepoRoot}\dist\internal\*"
  SetOutPath "$INSTDIR"
  File /r "${RepoRoot}\dist\licenses\*"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  WriteRegStr HKCU "Software\VynxSuite" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VynxSuite" "DisplayName" "${AppName}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VynxSuite" "DisplayVersion" "${AppVersion}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VynxSuite" "Publisher" "${AppPublisher}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VynxSuite" "DisplayIcon" "$INSTDIR\vynx.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VynxSuite" "UninstallString" '$\"$INSTDIR\uninstall.exe$\"'
  CreateDirectory "$SMPROGRAMS\Vynx"
  CreateShortCut "$SMPROGRAMS\Vynx\Vynx.lnk" "$INSTDIR\vynx.exe"
  CreateShortCut "$SMPROGRAMS\Vynx\Vynx Help.lnk" "$INSTDIR\vynx.exe" "--help"
  CreateShortCut "$SMPROGRAMS\Vynx\Vix Help.lnk" "$INSTDIR\vix.exe" "--help"
SectionEnd

Section /o "Add Vynx and Vix to the current user's PATH" SecPath
  ReadRegStr $0 HKCU "Environment" "Path"
  StrCpy $1 ";$0;"
  StrCpy $2 ";$INSTDIR;"
  ${StrStr} $3 $1 $2
  ${If} $3 == ""
    ${If} $0 == ""
      WriteRegExpandStr HKCU "Environment" "Path" "$INSTDIR"
    ${Else}
      WriteRegExpandStr HKCU "Environment" "Path" "$0;$INSTDIR"
    ${EndIf}
    WriteRegDWORD HKCU "Software\VynxSuite" "PathAdded" 1
    SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
  ${EndIf}
SectionEnd

Section /o "Create a desktop shortcut" SecDesktop
  CreateShortCut "$DESKTOP\Vynx.lnk" "$INSTDIR\vynx.exe"
SectionEnd

Function un.RemoveInstallPath
  ReadRegDWORD $0 HKCU "Software\VynxSuite" "PathAdded"
  ${If} $0 == 1
    ReadRegStr $0 HKCU "Environment" "Path"
    StrCpy $1 ";$0;"
    StrCpy $2 ";$INSTDIR;"
    ${UnStrRep} $1 $1 $2 ";"
    ${UnStrRep} $1 $1 ";;" ";"
    StrCpy $2 $1 1
    ${If} $2 == ";"
      StrCpy $1 $1 "" 1
    ${EndIf}
    StrLen $2 $1
    ${If} $2 > 0
      IntOp $2 $2 - 1
      StrCpy $3 $1 1 $2
      ${If} $3 == ";"
        StrCpy $1 $1 $2
      ${EndIf}
    ${EndIf}
    ${If} $1 == ""
      DeleteRegValue HKCU "Environment" "Path"
    ${Else}
      WriteRegExpandStr HKCU "Environment" "Path" "$1"
    ${EndIf}
    SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
  ${EndIf}
FunctionEnd

Section "Uninstall"
  Call un.RemoveInstallPath
  Delete "$SMPROGRAMS\Vynx\Vynx.lnk"
  Delete "$SMPROGRAMS\Vynx\Vynx Help.lnk"
  Delete "$SMPROGRAMS\Vynx\Vix Help.lnk"
  RMDir "$SMPROGRAMS\Vynx"
  Delete "$DESKTOP\Vynx.lnk"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VynxSuite"
  DeleteRegKey HKCU "Software\VynxSuite"
  RMDir /r "$INSTDIR"
SectionEnd
