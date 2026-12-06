param(
    [Parameter(Mandatory=$true)][string]$GamePath,
    [string]$PackagePath = ''
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($PackagePath)) { $PackagePath = Join-Path $PSScriptRoot '..\dist\FartCaptain-1.0.3' }
$package = (Resolve-Path -LiteralPath $PackagePath).Path
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('FartCaptain installer test ' + [guid]::NewGuid().ToString('N'))
$managed = Join-Path $fixture 'Fart Together_Data\Managed'
New-Item -ItemType Directory -Path $managed -Force | Out-Null
New-Item -ItemType File -Path (Join-Path $fixture 'Fart Together.exe') | Out-Null
$original = Join-Path $GamePath 'Fart Together_Data\Managed\Assembly-CSharp.dll'
$assembly = Join-Path $managed 'Assembly-CSharp.dll'
Copy-Item -LiteralPath $original -Destination $assembly
$expected = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
$sentinel = Join-Path $fixture 'unrelated.txt'
Set-Content -LiteralPath $sentinel -Value 'preserve this file'
$plugin = Join-Path $fixture 'BepInEx\plugins\FartCaptain\FartCaptain.dll'
$manifest = Join-Path $fixture '.fartcaptain-install.json'

& (Join-Path $package 'Install.ps1') -GamePath $fixture
if (!(Test-Path -LiteralPath $plugin)) { throw 'Plugin not installed.' }
if (!(Test-Path -LiteralPath $manifest)) { throw 'Ownership manifest missing.' }
Write-Output 'PASS installation into folder with spaces'

& (Join-Path $package 'Install.ps1') -GamePath $fixture
Write-Output 'PASS repeated install recognizes current version'

$previous = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
[IO.File]::WriteAllText($plugin, 'simulated previous owned plugin')
$previous.Version = '1.0.0'
($previous.Files | Where-Object { $_.Path -eq 'BepInEx\plugins\FartCaptain\FartCaptain.dll' }).Sha256 = (Get-FileHash -LiteralPath $plugin).Hash
$previous | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifest -Encoding UTF8
& (Join-Path $package 'Update.ps1') -GamePath $fixture
if ((Get-FileHash -LiteralPath $plugin).Hash -ne (Get-FileHash -LiteralPath (Join-Path $package 'payload\BepInEx\plugins\FartCaptain\FartCaptain.dll')).Hash) { throw 'Upgrade failed.' }
Write-Output 'PASS upgrade replaces only the owned plugin'

Add-Content -LiteralPath $plugin -Value 'user modified file'
$refused = $false
try { & (Join-Path $package 'Update.ps1') -GamePath $fixture } catch { $refused = $true }
if (!$refused) { throw 'Updater overwrote a modified plugin.' }
Write-Output 'PASS update refuses externally modified plugin'
& (Join-Path $package 'Uninstall.ps1') -GamePath $fixture
if (!(Test-Path -LiteralPath $plugin)) { throw 'Modified file was deleted.' }
if (!(Test-Path -LiteralPath $manifest)) { throw 'Modified file ownership record lost.' }
if (Test-Path -LiteralPath (Join-Path $fixture 'winhttp.dll')) { throw 'Unchanged loader not removed.' }
Write-Output 'PASS preserves modified files while removing owned loader'

Copy-Item -LiteralPath (Join-Path $package 'payload\BepInEx\plugins\FartCaptain\FartCaptain.dll') -Destination $plugin -Force
& (Join-Path $package 'Uninstall.ps1') -GamePath $fixture
if (Test-Path -LiteralPath $manifest) { throw 'Completed uninstall left ownership manifest.' }
if (!(Test-Path -LiteralPath $sentinel)) { throw 'Unrelated file was deleted.' }
if ((Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ne $expected) { throw 'Original game assembly changed.' }
Write-Output 'PASS uninstall preserves original game and unrelated files'

& (Join-Path $package 'Install.ps1') -GamePath $fixture
& (Join-Path $package 'Uninstall.ps1') -GamePath $fixture
Write-Output 'PASS reinstall after uninstall'

[IO.File]::WriteAllText($assembly, 'unsupported build')
$refused = $false
try { & (Join-Path $package 'Install.ps1') -GamePath $fixture } catch { $refused = $true }
if (!$refused -or (Test-Path -LiteralPath (Join-Path $fixture 'winhttp.dll'))) { throw 'Unsupported build was modified.' }
Write-Output 'PASS unsupported build rejected without installation'
Write-Output ('Fixture retained for inspection: ' + $fixture)
