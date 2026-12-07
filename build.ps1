# Rebuilds the app and then the single-file installer that embeds it.
# Usage: .\build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $root
try {
    dotnet publish src/OpenCool/OpenCool.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o src/OpenCool/publish
    if ($LASTEXITCODE -ne 0) { throw "App publish failed." }

    dotnet publish src/OpenCool.Installer/OpenCool.Installer.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o src/OpenCool.Installer/publish
    if ($LASTEXITCODE -ne 0) { throw "Installer publish failed." }

    Write-Host "Installer ready: src/OpenCool.Installer/publish/OpenCoolSetup.exe"
}
finally {
    Pop-Location
}
