$ErrorActionPreference="Stop"
Push-Location "$PSScriptRoot\.."
try {
    $dir=Join-Path $PWD ("build\Extract-"+[Guid]::NewGuid().ToString("N"))
    $package=Join-Path $PWD "dist\DualAudio-x64.msi"
    $log=Join-Path $PWD "build\Extract.log"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    $arguments='/a "'+$package+'" /qn /norestart TARGETDIR="'+$dir+'" /L*v "'+$log+'"'
    $result=Start-Process -FilePath "$env:windir\System32\msiexec.exe" -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($result.ExitCode -ne 0) {
        Get-Content -LiteralPath $log -Tail 40
        throw "MSI extraction failed with code $($result.ExitCode)."
    }
    $payload=Get-ChildItem -LiteralPath $dir -Recurse -Filter DualAudio.exe -File
    if(!$payload -or ($payload | Get-FileHash).Hash -ne (Get-FileHash dist\DualAudio.exe).Hash) {throw "MSI payload mismatch."}
    Write-Host "MSI extracted successfully. SHA-256 matches portable build."
} finally {Pop-Location}