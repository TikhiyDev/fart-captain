param([string]$GamePath = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Installer.Common.ps1')
$game = Resolve-FartTogetherGame $GamePath
Write-Host 'FartCaptain - host chaos panel for Fart Together Demo'
Write-Host "Game: $game"
$assembly = Join-Path $game 'Fart Together_Data\Managed\Assembly-CSharp.dll'
if ((Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ne '9C01F0789F8722492A8CEEFAF71F5500DCDC58489775A9CD27F7FD2955C6A9BB') {
    throw 'Game build differs from the inspected build. Rebuild and validate the mod first.'
}
$manifestPath = Join-Path $game '.fartcaptain-install.json'
if (Test-Path -LiteralPath $manifestPath) { & (Join-Path $PSScriptRoot 'Update.ps1') -GamePath $game; return }
foreach ($conflict in @('winhttp.dll','version.dll','doorstop_config.ini','BepInEx\core\BepInEx.dll','MelonLoader','.fartcaptain-install.json','.gasoverride-install.json')) {
    if (Test-Path -LiteralPath (Join-Path $game $conflict)) { throw "Existing loader or installation detected: $conflict. Nothing changed." }
}
$payload = Join-Path $PSScriptRoot 'payload'
if (!(Test-Path -LiteralPath (Join-Path $payload 'BepInEx\plugins\FartCaptain\FartCaptain.dll'))) { throw 'Package payload missing.' }
$backupRoot = Join-Path $env:LOCALAPPDATA ('FartCaptain\backups\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null
Backup-FartTogetherProfile $backupRoot
$copied = [System.Collections.Generic.List[object]]::new()
try {
    foreach ($file in Get-ChildItem -LiteralPath $payload -File -Recurse) {
        $relative = $file.FullName.Substring($payload.Length + 1)
        $destination = [IO.Path]::GetFullPath((Join-Path $game $relative))
        if (!$destination.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid package path.' }
        if (Test-Path -LiteralPath $destination) { throw "Refusing to overwrite: $destination" }
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        # Record before copy so an interrupted partial copy can also be rolled back.
        $copied.Add([pscustomobject]@{ Path = $relative; Sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash })
        Copy-Item -LiteralPath $file.FullName -Destination $destination
    }
    [pscustomobject]@{ Version = '1.0.3'; GamePath = $game; BackupPath = $backupRoot; Files = @($copied.ToArray()) } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
} catch {
    foreach ($item in $copied) {
        $destination = [IO.Path]::GetFullPath((Join-Path $game $item.Path))
        if ($destination.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $destination)) {
            Remove-Item -LiteralPath $destination -Force
        }
    }
    throw
}
Write-Host 'FART // CAPTAIN installed. Launch normally via Steam. F8: panel. F10: reset.'
Write-Host "Profile backup: $backupRoot"
Write-Host 'No original game assemblies were replaced.'
