[CmdletBinding()]
param([ValidateSet("Debug","Release")][string]$Configuration="Release",[switch]$Preview,[switch]$Test,[switch]$Package)
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
  $framework="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
  $compiler="$framework\csc.exe"
  if (!(Test-Path $compiler)) {throw "Windows x64 .NET Framework compiler not found."}
  $dir="build\$Configuration"
  New-Item -ItemType Directory -Path $dir,dist -Force | Out-Null
  $common=@("/nologo","/unsafe","/platform:x64","/warn:4","/r:System.Core.dll","/r:System.dll")
  if ($Configuration -eq "Debug") { $common+=@("/debug:full","/optimize-","/define:DEBUG") }
  else { $common+="/optimize+" }
  $ui=@("/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\PresentationFramework.dll",
    "/r:$framework\WPF\WindowsBase.dll","/r:System.Xaml.dll","/r:System.Windows.Forms.dll","/r:System.Drawing.dll",
    "/resource:src\UI\Main.xaml,Main.xaml","/resource:src\UI\Output.xaml,Output.xaml",
    "/win32manifest:src\DualAudio.manifest","/win32icon:src\DualAudio.ico",
    "src\Audio\*.cs","src\UI\*.cs","src\Settings.cs")
  & $compiler @common /target:winexe "/out:$dir\DualAudio.exe" @ui src\App.cs
  if ($LASTEXITCODE) {throw "Application build failed."}
  Write-Host "Built $dir\DualAudio.exe (x64)"
  if ($Preview) {
    & $compiler @common /target:exe /out:build\Preview.exe @ui tests\Preview.cs
    if ($LASTEXITCODE) {throw "Preview build failed."}
    & .\build\Preview.exe
    if ($LASTEXITCODE) {throw "Preview failed."}
  }
  if ($Test) {
    & $compiler @common /target:exe /nowarn:0649 /out:build\Tests.exe src\Audio\*.cs src\Settings.cs tests\Tests.cs
    if ($LASTEXITCODE) {throw "Tests build failed."}
    & .\build\Tests.exe
    if ($LASTEXITCODE) {throw "Engine tests failed."}
  }
  if ($Package) {
    if ($Configuration -ne "Release") {throw "Package a Release build."}
    & .\installer\Package.ps1
  }
} finally {Pop-Location}