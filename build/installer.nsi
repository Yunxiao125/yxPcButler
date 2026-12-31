!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
Unicode true

!define APP_VERSION "1.2.14"

Name "云霄电脑管家 yxPcButler v${APP_VERSION}"
OutFile "..\dist\yxPcButler Setup ${APP_VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\yxPcButler"
InstallDirRegKey HKCU "Software\yxPcButler" "InstallDir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma

VIProductVersion "1.2.14.0"
VIAddVersionKey "ProductName" "yxPcButler"
VIAddVersionKey "FileDescription" "云霄电脑管家安装程序"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"
VIAddVersionKey "FileVersion" "1.2.14.0"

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

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "云霄电脑管家仅支持 64 位 Windows 10 / 11 系统。"
    Abort
  ${EndIf}

  SetRegView 64
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    MessageBox MB_YESNO|MB_ICONEXCLAMATION "检测到当前系统缺少 .NET Framework 4.8 运行环境，运行程序可能会报错。$\r$\n$\r$\n是否立即前往微软官网下载安装 .NET Framework 4.8？$\r$\n（点击“否”可继续安装程序，安装完运行库后即可打开）" IDYES openNet IDNO contInst
    openNet:
      ExecShell "open" "https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48"
    contInst:
  ${EndIf}
FunctionEnd

Section "yxPcButler" SecMain
  SetOutPath "$INSTDIR"
  ExecWait 'taskkill /F /IM yxPcButler.exe' $0
  Sleep 450
  File "out\yxPcButler.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "Software\yxPcButler" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "DisplayName" "云霄电脑管家 yxPcButler"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "Publisher" "Yunxiao"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "DisplayIcon" "$INSTDIR\yxPcButler.exe"
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "NoRepair" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\yxPcButler" "EstimatedSize" 15360
  CreateDirectory "$SMPROGRAMS\yxPcButler"
  CreateShortcut "$SMPROGRAMS\yxPcButler\云霄电脑管家.lnk" "$INSTDIR\yxPcButler.exe"
  CreateShortcut "$SMPROGRAMS\yxPcButler\卸载 云霄电脑管家.lnk" "$INSTDIR\Uninstall.exe"
  Delete "$DESKTOP\yxPcButler.lnk"
  CreateShortcut "$DESKTOP\云霄电脑管家.lnk" "$INSTDIR\yxPcButler.exe"
SectionEnd

Section "Uninstall"
  ExecWait 'taskkill /F /IM yxPcButler.exe' $0
  Sleep 450
  Delete "$DESKTOP\云霄电脑管家.lnk"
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
