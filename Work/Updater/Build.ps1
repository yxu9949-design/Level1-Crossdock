param([Parameter(Mandatory=$true)][string]$Out,[switch]$TestOnly)
$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$argsList=@('/nologo','/codepage:65001','/optimize+','/target:exe','/platform:x64','/r:System.Web.Extensions.dll',"/out:$Out","/resource:$PSScriptRoot\public.xml,public.xml","$PSScriptRoot\Update.cs")
if($TestOnly){$argsList+='/define:FIXTURE'}
& $compiler @argsList
if($LASTEXITCODE -ne 0){throw 'C# build failed'}
Get-FileHash -LiteralPath $Out|Select-Object Path,Hash
