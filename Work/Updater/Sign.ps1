# Only for the publisher. The private key stays in the Windows user key store.
param([switch]$Init,[string]$Manifest,[string]$Destination)
$ErrorActionPreference='Stop'
$cp=[Security.Cryptography.CspParameters]::new(24)
$cp.KeyContainerName='Level1-Crossdock.Update.1497699263.v1'
if($Init){$cp.Flags=[Security.Cryptography.CspProviderFlags]::UseNonExportableKey}
else{$cp.Flags=[Security.Cryptography.CspProviderFlags]::UseExistingKey}
$rsa=[Security.Cryptography.RSACryptoServiceProvider]::new(3072,$cp)
try{
    $pub=Join-Path $PSScriptRoot 'public.xml'
    if($Init -and !(Test-Path -LiteralPath $pub)){
        [IO.File]::WriteAllText($pub,$rsa.ToXmlString($false),[Text.Encoding]::ASCII)
    }
    if($rsa.KeySize -ne 3072 -or $rsa.ToXmlString($false) -cne [IO.File]::ReadAllText($pub)){throw 'Signing key mismatch'}
    if($Init){Write-Host 'Verified public key' (Get-FileHash -LiteralPath $pub).Hash;return}
    $body=[IO.File]::ReadAllBytes($Manifest)
    $sig=$rsa.SignData($body,[Security.Cryptography.CryptoConfig]::MapNameToOID('SHA256'))
    $stream=[IO.File]::Open($Destination,[IO.FileMode]::CreateNew)
    try{$stream.Write($sig,0,$sig.Length);$stream.Write($body,0,$body.Length)}finally{$stream.Dispose()}
    Write-Host 'Signed catalog' (Get-FileHash -LiteralPath $Destination).Hash
}finally{$rsa.Dispose()}
