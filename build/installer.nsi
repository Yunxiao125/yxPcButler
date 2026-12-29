!include "MUI2.nsh"
Unicode true

!define APP_VERSION "1.2.2"

Name "云霄电脑管家 yxPcButler v${APP_VERSION}"
OutFile "..\dist\yxPcButler Setup ${APP_VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\yxPcButler"
InstallDirRegKey HKCU "Software\yxPcButler" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma

VIProductVersion "1.2.2.0"
VIAddVersionKey "ProductName" "yxPcButler"
VIAddVersionKey "FileDescription" "云霄电脑管家安装程序"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"
VIAddVersionKey "FileVersion" "1.2.2.0"

!define MUI_ICON "icon.ico"
!define MUI_UNICON "icon.ico"
!define MUI_ABORTWARNING

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\yxPcButler.exe"
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Section "yxPcButler" SecMain
  SetOutPath "$INSTDIR"
  ExecWait 'taskkill /F /IM yxPcButler.exe' $0
  File "out\yxPcButler.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "Software\yxPcButler" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "DisplayName" "云霄电脑管家 yxPcButler"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "DisplayIcon" "$INSTDIR\yxPcButler.exe"
  CreateDirectory "$SMPROGRAMS\yxPcButler"
  CreateShortcut "$SMPROGRAMS\yxPcButler\云霄电脑管家.lnk" "$INSTDIR\yxPcButler.exe"
  CreateShortcut "$SMPROGRAMS\yxPcButler\卸载 云霄电脑管家.lnk" "$INSTDIR\Uninstall.exe"
  CreateShortcut "$DESKTOP\yxPcButler.lnk" "$INSTDIR\yxPcButler.exe"
SectionEnd

Section "Uninstall"
  ExecWait 'taskkill /F /IM yxPcButler.exe' $0
  Delete "$DESKTOP\yxPcButler.lnk"
  Delete "$SMPROGRAMS\yxPcButler\云霄电脑管家.lnk"
  Delete "$SMPROGRAMS\yxPcButler\卸载 云霄电脑管家.lnk"
  RMDir "$SMPROGRAMS\yxPcButler"
  Delete "$INSTDIR\yxPcButler.exe"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "yxPcButler"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler"
  DeleteRegKey HKCU "Software\yxPcButler"
SectionEnd
