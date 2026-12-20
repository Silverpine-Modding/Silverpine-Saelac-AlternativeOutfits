param([Parameter(Mandatory=$true)][string]$Instance, [int]$Width=1280, [int]$Height=720)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
if ($Instance -notmatch '^AltOutfits-[a-f0-9]{10}$') { throw 'Expected the isolated test instance name.' }
$root = Join-Path $game "artifacts\$Instance\Game"
if ((Get-Content -LiteralPath (Join-Path $root 'quit-to-menu-test.instance') -Raw).Trim() -ne 'Isolated Alternative Outfits test' -or
    !(Test-Path -LiteralPath (Join-Path $root 'BepInEx\patchers\QuitToMenuTestIsolation.dll'))) { throw 'Missing profile isolation.' }
if (Get-Process -Name Silverpine -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $root 'Silverpine.exe')) { throw 'Test process is running.' }
$bin = Join-Path $PSScriptRoot 'bin\Release\netstandard2.1'
foreach ($name in 'AlternativeOutfits.dll','AlternativeOutfits.RuntimeChecks.dll') {
    Copy-Item -LiteralPath (Join-Path $bin $name) -Destination (Join-Path $root 'BepInEx\plugins') -Force
}
$arguments = "-screen-fullscreen 0 -screen-width $Width -screen-height $Height -logFile runtime-player.log"
$report = Join-Path $root 'report.txt'
Set-Content -LiteralPath $report -Value 'Waiting for the isolated test to start.'
$process = Start-Process -FilePath (Join-Path $root 'Silverpine.exe') -WorkingDirectory $root -ArgumentList $arguments -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(150000)) {
    $process.Kill()
    $process.WaitForExit()
    throw 'The isolated test timed out.'
}
Get-Content -LiteralPath $report
if ($process.ExitCode -ne 0 -or (Get-Content -LiteralPath $report -Tail 1) -ne 'PASS') { throw 'Review the isolated test report.' }
foreach ($log in 'runtime-player.log','BepInEx\LogOutput.log') {
    if (Select-String -LiteralPath (Join-Path $root $log) -Pattern 'Exception|\[Error\s*:|Assertion failed' -Quiet) {
        throw "Review the isolated game's $log for errors."
    }
}
