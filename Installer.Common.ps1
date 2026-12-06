function Find-FartTogetherGame {
    $steamRoots = @()
    foreach ($key in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam')) {
        $entry = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
        if ($null -ne $entry) {
            foreach ($field in @('SteamPath', 'InstallPath')) {
                if ($entry.$field) { $steamRoots += [string]$entry.$field }
            }
        }
    }
    if (${env:ProgramFiles(x86)}) { $steamRoots += Join-Path ${env:ProgramFiles(x86)} 'Steam' }
    $libraries = @($steamRoots)
    foreach ($steamRoot in ($steamRoots | Select-Object -Unique)) {
        $vdf = Join-Path $steamRoot 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($match in [regex]::Matches([IO.File]::ReadAllText($vdf), '"path"\s+"([^"]+)"')) {
                $libraries += $match.Groups[1].Value.Replace('\\', '\')
            }
        }
    }
    foreach ($library in ($libraries | Select-Object -Unique)) {
        $directory = 'Fart Together Demo'
        $manifest = Join-Path $library 'steamapps\appmanifest_5208630.acf'
        if (Test-Path -LiteralPath $manifest) {
            $match = [regex]::Match([IO.File]::ReadAllText($manifest), '"installdir"\s+"([^"]+)"')
            if ($match.Success) { $directory = $match.Groups[1].Value }
        }
        $candidate = Join-Path $library ('steamapps\common\' + $directory)
        if (Test-Path -LiteralPath (Join-Path $candidate 'Fart Together.exe')) { return $candidate }
    }
    return ''
}

function Resolve-FartTogetherGame([string]$GamePath) {
    if ([string]::IsNullOrWhiteSpace($GamePath)) { $GamePath = Find-FartTogetherGame }
    if ([string]::IsNullOrWhiteSpace($GamePath)) {
        $GamePath = (Read-Host 'Game folder containing Fart Together.exe').Trim().Trim('"')
    }
    if ([string]::IsNullOrWhiteSpace($GamePath)) { throw 'No game folder selected.' }
    $resolved = (Resolve-Path -LiteralPath $GamePath).Path.TrimEnd('\')
    if (!(Test-Path -LiteralPath (Join-Path $resolved 'Fart Together.exe'))) { throw 'Fart Together.exe not found.' }
    if (Get-Process -Name 'Fart Together' -ErrorAction SilentlyContinue) { throw 'Close Fart Together first.' }
    return $resolved
}

function Backup-FartTogetherProfile([string]$Destination) {
    $profile = Join-Path $env:USERPROFILE 'AppData\LocalLow\GamesMrkt\Fart Together'
    if (Test-Path -LiteralPath $profile) { Copy-Item -LiteralPath $profile -Destination (Join-Path $Destination 'profile') -Recurse }
    # This game stores real progress in PlayerPrefs, not only in LocalLow files.
    # Export is read-only with respect to the registry; installation never imports or changes it.
    if (Test-Path -LiteralPath 'HKCU:\Software\GamesMrkt\Fart Together') {
        & reg.exe export 'HKCU\Software\GamesMrkt\Fart Together' (Join-Path $Destination 'PlayerPrefs.reg') /y | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Could not back up PlayerPrefs. Nothing installed.' }
    }
}
