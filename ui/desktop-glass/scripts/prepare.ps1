[CmdletBinding()]
param([string]$Sdk, [switch]$Offline)
$ErrorActionPreference = 'Stop'
$version='1.0.4402.50'
$packageHash='CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
$files=[ordered]@{
 'lib/net462/Microsoft.Web.WebView2.Core.dll'='E0D7CE1A7CD11F5BA3CA15986EEF8FEE405B40B72AA69D0FA98030BAA910B9E7'
 'runtimes/win-x64/native/WebView2Loader.dll'='AAB9CEDC175F7C4173A864E4D8B5708CCDE7A2BD5FD07EA7365E85944E6AAFF3'
 'LICENSE.txt'='0AF8F1B807512AAE39C2AC1AA4D0CAE65CABECB6FD554B8439A5162A0D6ECA55'
 'NOTICE.txt'='106423785C5B7EBA0A8E61D1837F2132E9C828E20AD530F565D981C1DF60DD90'
}
function Test-GlassSdk([string]$path) {
 foreach($k in $files.Keys) {
  $file=Join-Path $path $k
  if(!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $files[$k]) { return $false }
 }
 return $true
}
$cache=Join-Path $env:LOCALAPPDATA "DesktopGlassBuild\WebView2\$version"
if ($Sdk) {
 $Sdk=(Resolve-Path -LiteralPath $Sdk).Path
 if (Test-Path -LiteralPath $Sdk -PathType Container) {
  if(!(Test-GlassSdk $Sdk)){throw "Expected an unpacked Microsoft.Web.WebView2 $version with matching hashes."}
  return $Sdk
 }
} else {
 $nuget=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{Join-Path $env:USERPROFILE '.nuget\packages'}
 foreach($p in $cache,(Join-Path $nuget "microsoft.web.webview2\$version")) {
  if(Test-GlassSdk $p){return $p}
 }
 if($Offline){throw "Missing SDK $version. Pass -Sdk <nupkg or unpacked directory> or allow the first download."}
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$work=Join-Path ([IO.Path]::GetTempPath()) ('dg-sdk-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
 if(!$Sdk){
  $Sdk=Join-Path $work 'sdk.nupkg'
  $url="https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
  Write-Host "Downloading Microsoft.Web.WebView2 $version from NuGet"
  $tls=[Net.ServicePointManager]::SecurityProtocol
  try {
   [Net.ServicePointManager]::SecurityProtocol=$tls -bor [Net.SecurityProtocolType]::Tls12
   $ProgressPreference='SilentlyContinue'
   Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $Sdk -TimeoutSec 90
  }finally{[Net.ServicePointManager]::SecurityProtocol=$tls}
 }
 if((Get-FileHash -LiteralPath $Sdk -Algorithm SHA256).Hash -ne $packageHash){throw "Package hash mismatch. Only Microsoft.Web.WebView2 $version is accepted."}
 $zip=[IO.Compression.ZipFile]::OpenRead($Sdk)
 try {
  foreach($k in $files.Keys){
   $dest=Join-Path $work $k
   [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
   [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($k),$dest)
  }
 } finally {$zip.Dispose()}
 if(!(Test-GlassSdk $work)){throw "SDK contents failed verification"}
 foreach($k in $files.Keys){
  $dest=Join-Path $cache $k
  [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
  [IO.File]::Copy((Join-Path $work $k),$dest,$true)
 }
 if(!(Test-GlassSdk $cache)){throw "SDK cache failed verification"}
 return $cache
}finally{Remove-Item -LiteralPath $work -Force -Recurse}
