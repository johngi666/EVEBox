[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Exe, [string]$Report)
$ErrorActionPreference='Stop'
$path=(Resolve-Path -LiteralPath $Exe).Path
if(!$Report){$Report=$path+'.verify.json'}
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$name='desktop-glass-verify-'+[guid]::NewGuid().ToString('N')
$run=Join-Path $base $name
$box=New-Item -ItemType Directory -Path $run -ErrorAction Stop
$initialTemp=$env:TEMP
$initialTmp=$env:TMP
try {
try {
 # The child and its short-lived WebView processes inherit a private scratch directory.
 $env:TEMP=$run
 $env:TMP=$run
 $p=Start-Process -FilePath $path -WindowStyle Hidden -ArgumentList '--verify' -PassThru
}finally{
 $env:TEMP=$initialTemp
 $env:TMP=$initialTmp
}
if(!$p.WaitForExit(85000)){
 if(!$p.HasExited){$p.Kill()}
 throw 'Timed out while checking the isolated test window.'
}
$file=Join-Path $run "desktop-glass-$($p.Id).json"
if(!(Test-Path -LiteralPath $file)){throw "No verify output. Exit $($p.ExitCode). Check OS, runtime and EXE path."}
$raw=[IO.File]::ReadAllText($file)
$test=ConvertFrom-Json -InputObject $raw
$dest=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Report)
[IO.File]::WriteAllText($dest,($test | ConvertTo-Json -Depth 15),[Text.UTF8Encoding]::new($false))
Remove-Item -LiteralPath $file
if($test.error){throw $test.error}
Write-Host "Engine=$($test.engine) DWM=$($test.dwm) Controls=$($test.controls) Exit=$($p.ExitCode)"
if($test.titleFonts.fonts){Write-Host "Title font: $($test.titleFonts.fonts.familyName -join ', ')"}
foreach($m in $test.modes){
 Write-Host "$($m.report.theme) $($m.report.material) alpha=$($m.alpha) active=$($m.active) min=$($m.report.min) count=$($m.report.count) unknown=$($m.report.unknown.Count) pass=$($m.pass)"
}
if($test.perf){Write-Host "Slider events=$($test.perf.events) mean=$($test.perf.uiMean)ms peak=$($test.perf.uiPeak)ms previewPeak=$($test.perf.previewPeak)ms stable=$($test.perf.stable)"}
Write-Host "Report $dest"
if($p.ExitCode -ne 0 -or !$test.pass){throw "Verification incomplete. Check report for system fallback, unsupported styles, token links or thresholds."}
}finally{
 if($box.FullName -ieq $run -and $box.Parent.FullName -ieq $base -and $box.Name -ceq $name -and
     $name -match '^desktop-glass-verify-[a-f0-9]{32}$'){
  for($i=0;$i -lt 50 -and (Test-Path -LiteralPath $run);$i++){
   try {
    $current=Get-Item -LiteralPath $run -Force
    if(($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $current.FullName -ine $run){break}
    Remove-Item -LiteralPath $run -Force -Recurse -ErrorAction Stop
   }catch{Start-Sleep -Milliseconds 120}
  }
  if(Test-Path -LiteralPath $run){Write-Warning "Temporary WebView profile still in use: $run"}
 }
}
