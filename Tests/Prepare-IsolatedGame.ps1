param([switch]$ParallelLoader, [switch]$CharacterTextLimits)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
$artifacts = Join-Path $game 'artifacts'
$test = Join-Path $artifacts ('AltOutfits-' + [guid]::NewGuid().ToString('N').Substring(0,10))
$root = Join-Path $test 'Game'
$isolation = Join-Path $game 'Plugin Development\QuitToMainMenu\Tests\Isolation'
dotnet build $isolation -c Release -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Could not build profile isolation patcher.' }
New-Item -ItemType Directory -Path $root | Out-Null
Set-Content -LiteralPath (Join-Path $root 'quit-to-menu-test.instance') -Value 'Isolated Alternative Outfits test'
foreach ($directory in 'Silverpine_Data\StreamingAssets','BepInEx\plugins','BepInEx\patchers') {
    New-Item -ItemType Directory -Path (Join-Path $root $directory) | Out-Null
}
foreach ($file in 'Silverpine.exe','UnityPlayer.dll','UnityCrashHandler64.exe','winhttp.dll','doorstop_config.ini','MonoBleedingEdge') {
    Copy-Item -LiteralPath (Join-Path $game $file) -Destination $root -Recurse
}
Get-ChildItem -LiteralPath (Join-Path $game 'Silverpine_Data') | Where-Object Name -ne 'StreamingAssets' |
    Copy-Item -Destination (Join-Path $root 'Silverpine_Data') -Recurse
Copy-Item -LiteralPath (Join-Path $game 'Silverpine_Data\StreamingAssets\PlayerCharacter_Example Custom Character.silc') -Destination (Join-Path $root 'Silverpine_Data\StreamingAssets')
if (Test-Path -LiteralPath (Join-Path $game 'preview.glb') -PathType Leaf) {
    Copy-Item -LiteralPath (Join-Path $game 'preview.glb') -Destination (Join-Path $root 'Silverpine_Data\sample.glb')
}
Copy-Item -LiteralPath (Join-Path $game 'BepInEx\core') -Destination (Join-Path $root 'BepInEx') -Recurse
Copy-Item -LiteralPath (Join-Path $isolation 'bin\Release\netstandard2.1\QuitToMenuTestIsolation.dll') -Destination (Join-Path $root 'BepInEx\patchers')
$dependencies = @('ModdingTools\ModdingTools','ModdingTools\Newtonsoft.Json','QOLCharSelector\QOLCharSelector',
    'PlayerCharacterSpriteScaler\PlayerCharacterSpriteScaler','PlayerDialogArt\PlayerDialogArt','QuitToMainMenu\QuitToMainMenu')
if ($ParallelLoader) { $dependencies += 'ParallelDefinitionLoader\ParallelDefinitionLoader' }
if ($CharacterTextLimits) { $dependencies += 'CharacterTextLimits\CharacterTextLimits' }
foreach ($name in $dependencies) {
    Copy-Item -LiteralPath (Join-Path $game "BepInEx\plugins\$name.dll") -Destination (Join-Path $root 'BepInEx\plugins')
}
Write-Output $root
