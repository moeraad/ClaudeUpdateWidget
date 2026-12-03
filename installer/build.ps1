# Publishes a self-contained x64 build and, if Inno Setup is available, compiles the installer.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# No debug info, so the binary doesn't carry local source paths.
dotnet publish "$root\ClaudeUpdateWidget.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:DebugSymbols=false -o "$root\dist\publish" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup' }

& $iscc "$PSScriptRoot\ClaudeUpdateWidget.iss"
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
