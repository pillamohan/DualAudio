param([switch]$Three,[switch]$DirectLast,[switch]$Dual,[switch]$Delay,[switch]$Pcm,[switch]$Resample,[switch]$Timing,[switch]$Calibrate)
$ErrorActionPreference="Stop"
Push-Location "$PSScriptRoot\.."
try {
New-Item -ItemType Directory -Force -Path build | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /unsafe /optimize+ /out:build\RouteTest.exe src\Audio\*.cs tests\RouteTest.cs
if ($LASTEXITCODE) {exit $LASTEXITCODE}
$flags=@()
if ($Three) {$flags+="three"}
if ($DirectLast) {$flags+="last"}
if ($Dual) {$flags+="dual"}
if ($Timing) {$flags+="verbose"}
if ($Calibrate) {$flags+="calibrate"}
if ($Delay) {$flags+="delay"}
if ($Pcm) {$flags+="pcm"}
if ($Resample) {$flags+="44100"}
& .\build\RouteTest.exe @flags
exit $LASTEXITCODE

} finally { Pop-Location }