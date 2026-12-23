param([string]$KeyPath=(Join-Path $env:LOCALAPPDATA 'MelanReleaseKeys\release-v1.dpapi'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Security
$version=(Get-Item "$PSScriptRoot\Melan.exe").VersionInfo.FileVersion
if($version -notmatch '^\d+\.\d+\.\d+\.0$'){throw 'Invalid version'}
$version=$version.Substring(0,$version.Length-2)
$setup=Join-Path $PSScriptRoot 'Melan-Setup.exe'
if((Get-Item $setup).VersionInfo.FileVersion -ne $version){throw 'Installer version mismatch'}
$hash=(Get-FileHash $setup -Algorithm SHA256).Hash
$bytes=[Text.Encoding]::ASCII.GetBytes($version+[char]10+$hash+[char]10)
$rsa=New-Object System.Security.Cryptography.RSACryptoServiceProvider(3072)
$rsa.PersistKeyInCsp=$false
try {
 $rsa.ImportCspBlob([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($KeyPath),$null,'CurrentUser'))
 if($rsa.ToXmlString($false) -cne [IO.File]::ReadAllText("$PSScriptRoot\release-public.xml").Trim()){throw 'Wrong release key'}
 $oid=[Security.Cryptography.CryptoConfig]::MapNameToOID('SHA256')
 $sig=$rsa.SignData($bytes,$oid)
 if(!$rsa.VerifyData($bytes,$oid,$sig)){throw 'Invalid signature'}
 [IO.File]::WriteAllBytes("$PSScriptRoot\update.txt",$bytes)
 [IO.File]::WriteAllBytes("$PSScriptRoot\update.sig",$sig)
} finally {$rsa.Dispose()}
