param([string]$GamePath = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Installer.Common.ps1')
$game = Resolve-FartTogetherGame $GamePath
$manifestPath = Join-Path $game '.fartcaptain-install.json'
if (!(Test-Path -LiteralPath $manifestPath)) { throw 'FartCaptain installation manifest not found. Use Install.cmd for a fresh install.' }
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.GamePath -ne $game) { throw 'Manifest belongs to another game folder.' }
$assembly = Join-Path $game 'Fart Together_Data\Managed\Assembly-CSharp.dll'
if ((Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ne '9C01F0789F8722492A8CEEFAF71F5500DCDC58489775A9CD27F7FD2955C6A9BB') { throw 'Unsupported game build. Nothing changed.' }
$relative = 'BepInEx\plugins\FartCaptain\FartCaptain.dll'
$owned = @($manifest.Files | Where-Object { $_.Path -eq $relative })
if ($owned.Count -ne 1) { throw 'Plugin ownership record missing or ambiguous.' }
$target = Join-Path $game $relative
$source = Join-Path $PSScriptRoot ('payload\' + $relative)
if (!(Test-Path -LiteralPath $source)) { throw 'Update payload missing.' }
if (!(Test-Path -LiteralPath $target)) { throw 'Installed plugin missing.' }
if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $owned[0].Sha256) { throw 'Installed plugin was modified outside the installer. Nothing overwritten.' }
$newHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
if ($newHash -eq $owned[0].Sha256 -and $manifest.Version -eq '1.0.3') { Write-Host 'FartCaptain 1.0.3 is already installed.'; return }
$backup = Join-Path $env:LOCALAPPDATA ('FartCaptain\backups\update-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $backup -Force | Out-Null
Backup-FartTogetherProfile $backup
Copy-Item -LiteralPath $target -Destination (Join-Path $backup 'FartCaptain.dll')
Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $backup 'install-manifest.json')
try {
    Copy-Item -LiteralPath $source -Destination $target -Force
    $owned[0].Sha256 = $newHash
    $manifest.Version = '1.0.3'
    $manifest | Add-Member -NotePropertyName LastUpdateBackup -NotePropertyValue $backup -Force
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
} catch {
    Copy-Item -LiteralPath (Join-Path $backup 'FartCaptain.dll') -Destination $target -Force
    Copy-Item -LiteralPath (Join-Path $backup 'install-manifest.json') -Destination $manifestPath -Force
    throw
}
Write-Host "FartCaptain updated to 1.0.3. Previous plugin and manifest: $backup"
