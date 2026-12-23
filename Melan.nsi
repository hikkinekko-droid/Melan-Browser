Unicode true
ManifestDPIAware true
RequestExecutionLevel user
!ifdef TEST_MODE
  SetCompress off
!else
  SetCompressor /SOLID lzma
  SetCompressorDictSize 16
!endif
!include "MUI2.nsh"
!include "nsDialogs.nsh"
!include "WinVer.nsh"
!include "x64.nsh"
!include "WordFunc.nsh"
!include "Payload.nsh"
!ifdef TEST_MODE
  !define ROOT "${__FILEDIR__}\SetupTools\check\Melan"
  !define LINKS "${__FILEDIR__}\SetupTools\check\Programs"
  !define DESK "${__FILEDIR__}\SetupTools\check\Desktop"
  !define REGKEY "Software\MelanSetupCheck-71BA31F3B883345EE3-Dir"
  OutFile "SetupTools\CheckInstaller.exe"
!else
  !define ROOT "$LOCALAPPDATA\Programs\Melan"
  !define LINKS "$SMPROGRAMS"
  !define DESK "$DESKTOP"
  !define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MelanBrowser"
  OutFile "Melan-Setup.exe"
!endif
Name "Melan"
InstallDir "${ROOT}"
InstallDirRegKey HKCU "${REGKEY}" "InstallLocation"
BrandingText "Melan  ·  ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1049 "ProductName" "Melan"
VIAddVersionKey /LANG=1049 "FileDescription" "Установщик браузера Melan"
VIAddVersionKey /LANG=1049 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1049 "LegalCopyright" "Melan"
!define MUI_ICON "Melan.ico"
!define MUI_UNICON "Melan.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\Melan.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Запустить Melan"
!define MUI_FINISHPAGE_TEXT "Браузер установлен для вашей учётной записи Windows.$\r$\n$\r$\nОткрыть Melan можно через меню «Пуск». Если у вас открыта старая версия Melan, закройте её перед запуском новой."
!define MUI_UNCONFIRMPAGE_TEXT_TOP "Удалить браузер Melan и созданные установщиком ярлыки? Профиль, пароли, расширения и настройки останутся на компьютере."
Var DesktopCheckbox
Var MakeDesktop

Var SetupDialog
Page custom Welcome AcceptChoice
!define MUI_PAGE_HEADER_TEXT "Куда установить Melan?"
!define MUI_PAGE_HEADER_SUBTEXT "Выберите папку браузера на нужном диске."
!define MUI_DIRECTORYPAGE_TEXT_TOP "Укажите путь или нажмите «Обзор…». Для новой установки выберите пустую папку. Для обновления оставьте текущий путь.$\r$\n$\r$\nПрофиль сохранится. При смене папки файлы прежней установки останутся на месте."
!define MUI_DIRECTORYPAGE_TEXT_DESTINATION "Папка Melan"
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE ValidateFolder
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"

Function .onInit
  SetShellVarContext current
  StrCpy $MakeDesktop 1
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP|MB_OK "Для этой версии Melan требуется 64-разрядная Windows 10 или 11." /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
  ReadRegStr $1 HKCU "${REGKEY}" "InstallLocation"
  ${If} $1 != ""
    ReadRegDWORD $MakeDesktop HKCU "${REGKEY}" "DesktopLink"
  ${EndIf}
FunctionEnd

Function ValidateFolder
  StrLen $0 $INSTDIR
  ${If} $0 < 4
  ${OrIf} $0 > 198
    MessageBox MB_ICONEXCLAMATION|MB_OK "Выберите отдельную папку с путём до 198 символов." /SD IDOK
    Goto invalid
  ${EndIf}
  ReadRegStr $1 HKCU "${REGKEY}" "InstallLocation"
  ${If} $1 == $INSTDIR
    IfFileExists "$INSTDIR\Melan.exe" writable
  ${EndIf}
  ClearErrors
  FindFirst $2 $3 "$INSTDIR\*"
  IfErrors writable
  loop:
    StrCmp $3 "" empty
    StrCmp $3 "." next
    StrCmp $3 ".." next
    FindClose $2
    MessageBox MB_ICONEXCLAMATION|MB_OK "В этой папке уже есть файлы. Выберите пустую папку или добавьте \Melan в конце пути." /SD IDOK
    Goto invalid
  next:
    FindNext $2 $3
    IfErrors empty
    Goto loop
  empty:
    FindClose $2
  writable:
    ClearErrors
    CreateDirectory "$INSTDIR"
    IfErrors denied
    GetTempFileName $4 "$INSTDIR"
    IfErrors denied
    Delete "$4"
    IfErrors denied
    Return
  denied:
    MessageBox MB_ICONEXCLAMATION|MB_OK "Нет доступа для записи. Выберите папку, доступную вашей учётной записи Windows." /SD IDOK
  invalid:
    IfSilent 0 +2
    SetErrorLevel 2
    Abort
FunctionEnd

Function Welcome
  !insertmacro MUI_HEADER_TEXT "Установка Melan" "Браузер для текущей учётной записи Windows"
  nsDialogs::Create 1018
  Pop $SetupDialog
  ${If} $SetupDialog == error
    Abort
  ${EndIf}
  ${NSD_CreateLabel} 0 2u 100% 24u "Будут установлены Melan, встроенный блокировщик MelanBlock и сетевой модуль."
  Pop $0
  ${NSD_CreateLabel} 0 34u 100% 24u "На следующем шаге можно выбрать диск и папку установки."
  Pop $0
  ${NSD_CreateCheckbox} 0 66u 100% 15u "Создать ярлык на рабочем столе"
  Pop $DesktopCheckbox
  ${NSD_SetState} $DesktopCheckbox $MakeDesktop
  ${NSD_CreateLabel} 0 96u 100% 45u "Ярлык появится в меню «Пуск». Если нужен WebView2, установщик Microsoft скачает его через интернет. Настройки браузера и данные сайтов сохранятся."
  Pop $0
  nsDialogs::Show
FunctionEnd
Function AcceptChoice
  ${NSD_GetState} $DesktopCheckbox $MakeDesktop
FunctionEnd

!macro CheckRunning
  retry:
  IfFileExists "$INSTDIR\Melan.exe" 0 ready
  ClearErrors
  FileOpen $0 "$INSTDIR\Melan.exe" a
  IfErrors locked
  FileClose $0
  Goto ready
  locked:
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Закройте установленный Melan и нажмите «Повторить». Открытые окна не будут закрыты автоматически." /SD IDCANCEL IDRETRY retry
  SetErrorLevel 3
  Abort
  ready:
!macroend

Section "Melan"
  Call ValidateFolder
  !insertmacro CheckRunning
  Call DetectWebView
  ${If} $RuntimeOK == 0
    DetailPrint "Установка Microsoft Edge WebView2…"
    InitPluginsDir
    SetOutPath "$PLUGINSDIR"
    File "SetupTools\MicrosoftEdgeWebview2Setup.exe"
    ExecWait '"$PLUGINSDIR\MicrosoftEdgeWebview2Setup.exe" /silent /install' $1
    Call DetectWebView
    ${If} $RuntimeOK == 0
      MessageBox MB_ICONSTOP|MB_OK "Не удалось установить WebView2. Проверьте подключение к интернету и повторите установку." /SD IDOK
      SetErrorLevel 4
      Abort
    ${EndIf}
  ${EndIf}
  !insertmacro InstallBrowser
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateDirectory "${LINKS}"
  ReadRegDWORD $2 HKCU "${REGKEY}" "StartLink"
  StrCmp $2 1 writeStart
  IfFileExists "${LINKS}\Melan.lnk" alreadyLinked
    writeStart:
    CreateShortcut "${LINKS}\Melan.lnk" "$INSTDIR\Melan.exe" "" "$INSTDIR\Melan.exe" 0
    WriteRegDWORD HKCU "${REGKEY}" "StartLink" 1
  alreadyLinked:
  ReadRegDWORD $2 HKCU "${REGKEY}" "DesktopLink"
  ${If} $MakeDesktop == 1
    CreateDirectory "${DESK}"
    StrCmp $2 1 writeDesktop
    IfFileExists "${DESK}\Melan.lnk" present
    writeDesktop:
      CreateShortcut "${DESK}\Melan.lnk" "$INSTDIR\Melan.exe" "" "$INSTDIR\Melan.exe" 0
      WriteRegDWORD HKCU "${REGKEY}" "DesktopLink" 1
    present:
  ${ElseIf} $2 == 1
    Delete "${DESK}\Melan.lnk"
    WriteRegDWORD HKCU "${REGKEY}" "DesktopLink" 0
  ${Else}
    WriteRegDWORD HKCU "${REGKEY}" "DesktopLink" 0
  ${EndIf}
  WriteRegStr HKCU "${REGKEY}" "DisplayName" "Melan"
  WriteRegStr HKCU "${REGKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${REGKEY}" "DisplayIcon" "$INSTDIR\Melan.exe"
  WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${REGKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${REGKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${REGKEY}" "EstimatedSize" 87200
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  ReadRegStr $0 HKCU "${REGKEY}" "InstallLocation"
  ${If} $0 != $INSTDIR
    SetErrorLevel 5
    Abort
  ${EndIf}
  !insertmacro CheckRunning
  ReadRegDWORD $1 HKCU "${REGKEY}" "StartLink"
  ReadRegDWORD $2 HKCU "${REGKEY}" "DesktopLink"
  ${If} $1 == 1
    Delete "${LINKS}\Melan.lnk"
  ${EndIf}
  ${If} $2 == 1
    Delete "${DESK}\Melan.lnk"
  ${EndIf}
  Delete "$INSTDIR\Melan.exe"
  Delete "$INSTDIR\WebView2Loader.dll"
  Delete "$INSTDIR\Microsoft.Web.WebView2.Core.dll"
  Delete "$INSTDIR\Microsoft.Web.WebView2.WinForms.dll"
  Delete "$INSTDIR\${NETWORK}\sing-box.exe"
  Delete "$INSTDIR\${NETWORK}\libcronet.dll"
  Delete "$INSTDIR\${NETWORK}\LICENSE"
  RMDir "$INSTDIR\${NETWORK}"
  RMDir "$INSTDIR\network"
  Delete "$INSTDIR\filters\light.txt"
  Delete "$INSTDIR\filters\SOURCES.txt"
  Delete "$INSTDIR\filters\LICENSE"
  RMDir "$INSTDIR\filters"
  Delete "$INSTDIR\licenses\WebView2-LICENSE.txt"
  Delete "$INSTDIR\licenses\WebView2-NOTICE.txt"
  RMDir "$INSTDIR\licenses"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${REGKEY}"
SectionEnd

