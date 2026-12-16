[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Game
)
$ErrorActionPreference = 'Stop'
$Game = (Resolve-Path -LiteralPath $Game).Path
$managed = Join-Path $Game 'Koikatu_Data\Managed'
$core = Join-Path $Game 'BepInEx\core'
$csc = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$dest = Join-Path $PSScriptRoot 'bin'
[void][IO.Directory]::CreateDirectory($dest)
$refs = @(
    "$managed\mscorlib.dll","$managed\System.dll","$managed\System.Core.dll","$managed\UnityEngine.dll",
    "$managed\UnityEngine.UI.dll","$managed\Assembly-CSharp.dll","$managed\Assembly-CSharp-firstpass.dll",
    "$core\BepInEx.dll","$core\0Harmony.dll"
)
$options = @('/nologo','/noconfig','/nostdlib+','/codepage:65001','/langversion:5','/optimize+','/target:library','/platform:anycpu','/warn:4')
foreach($file in $refs){
    if(-not (Test-Path -LiteralPath $file -PathType Leaf)){ throw "Missing reference $file" }
    $options += "/reference:$file"
}
$sources = @(Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File | ForEach-Object FullName)
& $csc @options "/out:$dest\KK-AutoFit.dll" @sources
if($LASTEXITCODE -ne 0){throw 'Plugin compilation failed'}
Get-FileHash -LiteralPath "$dest\KK-AutoFit.dll" | Format-List Hash,Path
