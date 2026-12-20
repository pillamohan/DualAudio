param([ValidateSet("list","bt","pair")][string]$Mode="list")
$ErrorActionPreference="Stop"
Push-Location "$PSScriptRoot\.."
try {
New-Item -ItemType Directory -Force -Path build | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /unsafe /optimize+ /out:build\Probe.exe src\Audio\CoreAudio.cs src\Audio\Devices.cs src\Audio\Streams.cs tests\Probe.cs
if ($LASTEXITCODE) {exit $LASTEXITCODE}
if ($Mode -eq "list") { & .\build\Probe.exe } else { & .\build\Probe.exe $Mode }
exit $LASTEXITCODE

} finally { Pop-Location }