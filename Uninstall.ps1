param([string]$GamePath = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Installer.Common.ps1')
$game = Resolve-FartTogetherGame $GamePath
$manifestPath = Join-Path $game '.fartcaptain-install.json'
if (!(Test-Path -LiteralPath $manifestPath)) { throw 'Installation manifest not found. Nothing changed.' }
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.GamePath -ne $game) { throw 'Manifest belongs to a different game folder.' }
$remaining = [System.Collections.Generic.List[object]]::new()
# Validate all paths before removing anything. Remove only individual owned files, never folders recursively.
foreach ($item in $manifest.Files) {
    $path = [IO.Path]::GetFullPath((Join-Path $game $item.Path))
    if (!$path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Manifest path escapes game folder.' }
}
foreach ($item in $manifest.Files) {
    $path = [IO.Path]::GetFullPath((Join-Path $game $item.Path))
    if (!(Test-Path -LiteralPath $path)) { continue }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $item.Sha256) { Remove-Item -LiteralPath $path -Force }
    else { $remaining.Add($item); Write-Warning "Modified file preserved: $path" }
}
if ($remaining.Count -eq 0) { Remove-Item -LiteralPath $manifestPath -Force }
else { $manifest.Files = @($remaining.ToArray()); $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8 }
Write-Host 'Uninstall finished. Backups, generated logs/configs and modified files were preserved.'
