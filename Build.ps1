param([string]$GamePath = '', [switch]$SkipCompatibilityCheck)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Installer.Common.ps1')
if ([string]::IsNullOrWhiteSpace($GamePath)) { $GamePath = Find-FartTogetherGame }
if ([string]::IsNullOrWhiteSpace($GamePath)) { throw 'Game not found. Pass -GamePath with your Fart Together Demo folder.' }
Push-Location $PSScriptRoot
try {
    dotnet build src\FartCaptain.csproj -c Release --nologo "-p:GameDir=$GamePath"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if (!$SkipCompatibilityCheck) {
        dotnet run --project tests\Verify.csproj -c Release -- $GamePath
        if ($LASTEXITCODE -ne 0) { throw 'Compatibility validation failed.' }
    }
    $package = Join-Path $PSScriptRoot 'dist\FartCaptain-1.0.3'
    $payload = Join-Path $package 'payload'
    New-Item -ItemType Directory -Path $payload -Force | Out-Null
    Copy-Item -Path 'tools\BepInEx-5.4.23.5\*' -Destination $payload -Recurse -Force
    $plugin = Join-Path $payload 'BepInEx\plugins\FartCaptain'
    New-Item -ItemType Directory -Path $plugin -Force | Out-Null
    Copy-Item -LiteralPath 'src\bin\Release\net472\FartCaptain.dll' -Destination $plugin -Force
    Copy-Item -LiteralPath 'Install.cmd','Install.ps1','Update.cmd','Update.ps1','Uninstall.cmd','Uninstall.ps1','Installer.Common.ps1','README.md','THIRD-PARTY.md','LICENSE','CHANGELOG.md' -Destination $package -Force
    Compress-Archive -Path (Join-Path $package '*') -DestinationPath 'dist\FartCaptain-1.0.3.zip' -Force
    $hash = Get-FileHash -LiteralPath 'dist\FartCaptain-1.0.3.zip' -Algorithm SHA256
    ($hash.Hash.ToLowerInvariant() + '  FartCaptain-1.0.3.zip') | Set-Content -LiteralPath 'dist\FartCaptain-1.0.3.zip.sha256' -Encoding ASCII
    $hash
} finally { Pop-Location }
