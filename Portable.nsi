Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SilentInstall silent
SetCompressor /SOLID lzma
SetCompressorDictSize 16
!include "LogicLib.nsh"
!include "WinVer.nsh"
!include "x64.nsh"
!include "WordFunc.nsh"
!include "Payload.nsh"
Name "Melan Portable"
Icon "Melan.ico"
OutFile "Melan-Portable.exe"
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1049 "ProductName" "Melan"
VIAddVersionKey /LANG=1049 "FileDescription" "Браузер Melan без установки"
VIAddVersionKey /LANG=1049 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1049 "LegalCopyright" "Melan"

Section
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP|MB_OK "Для этой версии Melan требуется 64-разрядная Windows 10 или 11."
    SetErrorLevel 1
    Abort
  ${EndIf}
  Call DetectWebView
  ${If} $RuntimeOK == 0
    MessageBox MB_ICONSTOP|MB_OK "Для запуска нужен Microsoft Edge WebView2. Запустите Melan-Setup.exe, чтобы установить его."
    SetErrorLevel 4
    Abort
  ${EndIf}
  ; Keep the browser binaries and helper together until the browser exits.
  ; NSIS removes its private temporary directory when the launcher exits.
  InitPluginsDir
  StrCpy $INSTDIR "$PLUGINSDIR\Melan"
  !insertmacro InstallBrowser
  ClearErrors
  ExecWait '"$INSTDIR\Melan.exe"' $0
  IfErrors launchFailed
  SetOutPath "$TEMP"
  SetErrorLevel $0
  Goto done
  launchFailed:
    MessageBox MB_ICONSTOP|MB_OK "Не удалось запустить Melan из временной папки. Попробуйте обычный установщик Melan-Setup.exe."
    SetErrorLevel 2
  done:
SectionEnd
