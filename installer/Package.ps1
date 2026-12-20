$ErrorActionPreference="Stop"
Push-Location "$PSScriptRoot\.."
try {
    if (!(Test-Path dist\DualAudio.exe) -or
        (Get-FileHash build\Release\DualAudio.exe).Hash -ne (Get-FileHash dist\DualAudio.exe).Hash) {
        Copy-Item -LiteralPath build\Release\DualAudio.exe -Destination dist\DualAudio.exe -Force
    }
    & "$env:windir\System32\makecab.exe" /D CompressionType=MSZIP build\Release\DualAudio.exe build\DualAudio.cab
    if ($LASTEXITCODE) {throw "Cabinet creation failed."}
    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /r:Microsoft.CSharp.dll /out:build\MakeMsi.exe installer\MakeMsi.cs
    if ($LASTEXITCODE) {throw "Installer build failed."}
    & .\build\MakeMsi.exe
    if ($LASTEXITCODE) {throw "MSI authoring failed."}
    if (Test-Path .\README.md) {
        Compress-Archive -Path dist\DualAudio.exe,README.md,docs,driver -DestinationPath dist\DualAudio-portable-x64.zip -Force
        Compress-Archive -Path src,tests,installer,driver,docs,.gitignore,Build.ps1,DualAudio.csproj,README.md -DestinationPath dist\DualAudio-source.zip -Force
    }
    Get-ChildItem dist -File | Where-Object {$_.Extension -in ".exe",".msi",".zip"} |
        Get-FileHash -Algorithm SHA256 | ForEach-Object { $_.Hash+"  "+[IO.Path]::GetFileName($_.Path) } |
        Set-Content -Encoding ASCII -Path dist\SHA256SUMS.txt
} finally {Pop-Location}