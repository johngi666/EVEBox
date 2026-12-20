[CmdletBinding()]
param(
 [Parameter(Mandatory=$true)][string]$InputPath,
 [Parameter(Mandatory=$true)][ValidatePattern('^[a-z][a-z0-9-]{1,39}(\.[a-z][a-z0-9-]{0,39})+$')][string]$AppId,
 [string]$Title, [string]$OutDir,
 [switch]$Cards, [switch]$Motion, [string]$Scene,
 [ValidateSet('system','full','subset')][string]$Font='system',
 [string]$FontFile="$env:WINDIR\Fonts\NotoSansSC-VF.ttf", [string]$ExtraText,
 [string]$Sdk, [switch]$Offline
)
$ErrorActionPreference='Stop'
$AppId=$AppId.ToLowerInvariant()
if($AppId.Length -gt 96 -or $AppId -notmatch '^[a-z0-9.-]+$' -or $AppId -match '^(con|aux|prn|nul|com[1-9]|lpt[1-9])\.'){throw 'Use a short reverse-domain ID, e.g. org.example.paper'}
if(!$Title){$Title=$AppId}
if($Title -match '[\x00-\x1f]' -or $Title.Length -gt 80){throw 'Title must be a single line, up to 80 characters.'}
if(![Environment]::Is64BitProcess -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64'){throw 'Run the x64 edition of Windows PowerShell on Windows 11 x64.'}
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if(!(Test-Path -LiteralPath "$fx\csc.exe")){throw 'Missing .NET Framework 4.x csc.exe'}
$root=Split-Path -Parent $PSScriptRoot
$src=Get-Item -LiteralPath $InputPath -Force
if($src.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Supply a regular HTML file or static output directory.'}
if(!$OutDir){$OutDir=Join-Path (Get-Location) "out\$AppId"}
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
if($src.PSIsContainer -and ($out+'\').StartsWith($src.FullName.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Choose -OutDir outside the input directory.'}
if($ExtraText){$ExtraText=(Resolve-Path -LiteralPath $ExtraText).Path}
if($Font -ne 'system'){$FontFile=(Resolve-Path -LiteralPath $FontFile).Path}
$utf=[Text.UTF8Encoding]::new($false,$true)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$work=Join-Path ([IO.Path]::GetTempPath()) ('dg-build-'+[guid]::NewGuid().ToString('N'))
$site=Join-Path $work 'site'
$ui=Join-Path $site '_dg'
[IO.Directory]::CreateDirectory($ui) | Out-Null

function Copy-GlassSite([string]$folder,[string]$to) {
 foreach ($f in Get-ChildItem -LiteralPath $folder -Force) {
  if($f.Name.StartsWith('.') -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint)){continue}
  $dst=Join-Path $to $f.Name
  if($f.PSIsContainer){
   if($f.Name -in @('node_modules','_dg','src','.git')){throw "Input must be a clean static build. Reserved directory: $($f.Name)"}
   [IO.Directory]::CreateDirectory($dst) | Out-Null
   Copy-GlassSite $f.FullName $dst
  }elseif($f.Extension -match '^\.(html?|m?js|css|json|svg|png|jpe?g|webp|gif|avif|ico|woff2?|ttf|otf|txt|wasm|webmanifest|mp[34]|webm|wav|ogg|vtt)$'){
   [IO.File]::Copy($f.FullName,$dst)
  }else{Write-Warning "Excluded: $($f.Name)"}
 }
}
try{
 if($src.PSIsContainer){ Copy-GlassSite $src.FullName $site }
 elseif($src.Extension -match '^\.html?$'){[IO.File]::Copy($src.FullName,"$site\index.html")}
 else{throw 'Pass one UTF-8 HTML file or a static build directory containing index.html.'}
 if(!(Test-Path -LiteralPath "$site\index.html")){throw 'index.html missing at the root of the static build.'}
 foreach($file in 'shell.html','shell.css','shell.js','glass.css','page.js'){
  [IO.File]::Copy("$root\assets\web\$file","$ui\$file")
 }
 $links='<link rel="stylesheet" href="/_dg/glass.css"><script src="/_dg/page.js"></script>'
 if($Motion){
  [IO.File]::Copy("$root\assets\web\motion.js","$ui\motion.js")
  $links+='<script src="/_dg/motion.js" defer></script>'
 }
 # Inject into the staged entry only. No rewriting of scripts, inline images or user files.
 $html=[IO.File]::ReadAllText("$site\index.html",$utf)
 $start=[regex]::Match($html,'(?is)<head(?=\s|>)[^>]*>')
 if(!$start.Success){$start=[regex]::Match($html,'(?is)<html(?=\s|>)[^>]*>')}
 if(!$start.Success){$start=[regex]::Match($html,'(?is)^\s*<!doctype[^>]*>')}
 $idx=$start.Index+$start.Length
 [IO.File]::WriteAllText("$site\index.html",$html.Insert($idx,$links),$utf)
 $scenePath=''
 if($Scene){
  $image=Get-Item -LiteralPath $Scene
  if($image.Extension -notmatch '^\.(png|jpe?g|webp)$'){throw 'Use a local PNG, JPEG or WebP scene.'}
  $scenePath='/_dg/scene'+$image.Extension.ToLowerInvariant()
  [IO.File]::Copy($image.FullName,($site+$scenePath))
 }
 [IO.Directory]::CreateDirectory("$work\licenses") | Out-Null
 [IO.File]::Copy("$root\LICENSE","$work\licenses\MIT.txt")
 if($Font -ne 'system'){
  if($Font -eq 'full'){
   [IO.File]::Copy($FontFile,"$ui\reading.ttf");$face='reading.ttf'
  }else{
   $argList=@("$PSScriptRoot\subset.py",$FontFile,"$ui\reading.woff2",$site)
   if($ExtraText){$argList+=$ExtraText}
   & python -X utf8 @argList | Out-Host
   if($LASTEXITCODE){throw 'Subset requires Python with fonttools and brotli.'}
   $face='reading.woff2'
  }
  $def="@font-face{font-family:DGReading;src:url('/_dg/$face');font-weight:100 900;font-display:swap}"
  [IO.File]::AppendAllText("$ui\glass.css",$def,$utf)
  [IO.File]::Copy("$root\licenses\OFL.txt","$work\licenses\OFL.txt")
 }
 $sdkPath=& "$PSScriptRoot\prepare.ps1" -Sdk $Sdk -Offline:$Offline
 [IO.File]::Copy("$sdkPath\lib\net462\Microsoft.Web.WebView2.Core.dll","$work\Microsoft.Web.WebView2.Core.dll")
 [IO.File]::Copy("$sdkPath\runtimes\win-x64\native\WebView2Loader.dll","$work\WebView2Loader.dll")
 foreach($n in 'LICENSE.txt','NOTICE.txt'){[IO.File]::Copy("$sdkPath\$n","$work\licenses\WebView2-$n")}
 [IO.Compression.ZipFile]::CreateFromDirectory($site,"$work\site.zip",[IO.Compression.CompressionLevel]::Optimal,$false,$utf)
 [IO.File]::WriteAllLines("$work\config.txt",[string[]]@($AppId,$Title,$Cards.IsPresent.ToString(),$scenePath,$Font),$utf)
 Copy-Item -Path "$root\assets\windows\*" -Destination $work
 [IO.File]::Copy("$PSScriptRoot\audit.js","$work\audit.js")
 $refs=@('System','System.Core','System.Drawing','System.Windows.Forms','System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime','System.Numerics','System.Numerics.Vectors','System.ObjectModel','System.IO.Compression','System.Web.Extensions')
 $asm=@('/reference:Microsoft.Web.WebView2.Core.dll')
 foreach($r in $refs){if(Test-Path "$fx\$r.dll"){$asm+="/reference:$fx\$r.dll"}}
 foreach($r in 'Foundation','UI','System','Graphics','ApplicationModel','Services','Storage','Data','Devices','Media'){$asm+="/reference:$env:WINDIR\System32\WinMetadata\Windows.$r.winmd"}
 $resources=@()
 foreach($r in 'site.zip','config.txt','audit.js','Microsoft.Web.WebView2.Core.dll','WebView2Loader.dll'){$resources+="/resource:$r,$r"}
 foreach($f in Get-ChildItem -LiteralPath "$work\licenses"){$resources+="/resource:licenses\$($f.Name),license.$($f.Name)"}
 Push-Location -LiteralPath $work
 try {
  $sources=@(Get-ChildItem -File -Filter '*.cs' | ForEach-Object {$_.Name})
  & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /win32manifest:app.manifest /out:host.exe $asm $resources $sources | Out-Host
  if($LASTEXITCODE){throw 'Compilation failed.'}
 }finally{Pop-Location}
 [IO.Directory]::CreateDirectory($out) | Out-Null
 $exe=Join-Path $out "$AppId.exe"
 [IO.File]::Copy("$work\host.exe",$exe,$true)
 [IO.Directory]::CreateDirectory("$out\licenses") | Out-Null
 foreach($f in Get-ChildItem -LiteralPath "$work\licenses"){[IO.File]::Copy($f.FullName,"$out\licenses\$($f.Name)",$true)}
 Write-Host "Built $exe"
 Get-Item -LiteralPath $exe
}finally{Remove-Item -LiteralPath $work -Recurse -Force}
