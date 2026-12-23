$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path 'SetupTools' | Out-Null
    $compiler='SetupTools\nsis-3.13\makensis.exe'
    if(!(Test-Path -LiteralPath $compiler)){
        curl.exe -fsSL --max-time 90 'https://github.com/tauri-apps/binary-releases/releases/download/nsis-3.13/nsis-3.13.zip' -o 'SetupTools\nsis.zip'
        if($LASTEXITCODE -or (Get-FileHash 'SetupTools\nsis.zip').Hash -ne 'BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8'){throw 'NSIS checksum failed'}
        Expand-Archive -LiteralPath 'SetupTools\nsis.zip' -DestinationPath 'SetupTools'
    }
    $bootstrap='SetupTools\MicrosoftEdgeWebview2Setup.exe'
    if(!(Test-Path -LiteralPath $bootstrap)){
        curl.exe -fsSL --max-time 90 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -o $bootstrap
        if($LASTEXITCODE){throw 'WebView2 download failed'}
    }
    $signature=Get-AuthenticodeSignature -LiteralPath $bootstrap
    if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation'){throw 'WebView2 signature failed'}
    & $compiler '/V3' '/INPUTCHARSET' 'UTF8' '.\Melan.nsi'
    if($LASTEXITCODE){throw 'Installer build failed'}
    & $compiler '/V3' '/INPUTCHARSET' 'UTF8' '.\Portable.nsi'
    if($LASTEXITCODE){throw 'Portable build failed'}
} finally {Pop-Location}
