!insertmacro VersionCompare
!define WVKEY "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
!define VERSION "1.1.0"
!define NETWORK "network\sing-box-1.14.10-windows-amd64"
Var RuntimeOK
Function DetectWebView
  StrCpy $RuntimeOK 0
  SetRegView 32
  ReadRegStr $0 HKLM "${WVKEY}" "pv"
  ReadRegStr $1 HKCU "${WVKEY}" "pv"
  ${VersionCompare} "$0" "131.0.7903.40" $2
  ${VersionCompare} "$1" "131.0.7903.40" $3
  ${If} $2 != 2
  ${OrIf} $3 != 2
    StrCpy $RuntimeOK 1
  ${EndIf}
FunctionEnd

!macro InstallBrowser
  SetOutPath "$INSTDIR"
  File "Melan.exe"
  File "WebView2Loader.dll"
  File "Microsoft.Web.WebView2.Core.dll"
  File "Microsoft.Web.WebView2.WinForms.dll"
  SetOutPath "$INSTDIR\${NETWORK}"
  File "${NETWORK}\sing-box.exe"
  File "${NETWORK}\libcronet.dll"
  File "${NETWORK}\LICENSE"
  SetOutPath "$INSTDIR\filters"
  File "filters\light.txt"
  File "filters\SOURCES.txt"
  File "filters\LICENSE"
  SetOutPath "$INSTDIR\licenses"
  File "licenses\WebView2-LICENSE.txt"
  File "licenses\WebView2-NOTICE.txt"
  SetOutPath "$INSTDIR"
!macroend

