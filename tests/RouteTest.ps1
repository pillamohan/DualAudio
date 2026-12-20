param([switch]$Dual,[switch]$Delay,[switch]$Pcm,[switch]$Resample)
$ErrorActionPreference="Stop"
Push-Location "$PSScriptRoot\.."
try {
New-Item -ItemType Directory -Force -Path build | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /unsafe /optimize+ /out:build\RouteTest.exe src\Audio\*.cs tests\RouteTest.cs
if ($LASTEXITCODE) {exit $LASTEXITCODE}
$flags=@()
if ($Dual) {$flags+="dual"}
if ($Delay) {$flags+="delay"}
if ($Pcm) {$flags+="pcm"}
if ($Resample) {$flags+="44100"}
& .\build\RouteTest.exe @flags
exit $LASTEXITCODE

} finally { Pop-Location }