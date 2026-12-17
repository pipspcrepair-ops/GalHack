# Builds a prototype and runs one headless test scene through the machine-wide queue (at most 4 Godot runs at once, owner 22 Nov).
# Exits non-zero on failure. The build waits while a pause is up (a quiet window measures frames, and builds skew its numbers).
#   .\tools\test.ps1
#   .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StartTest.tscn -Extra '--seed=123','--type=canyon'   # a replay: two arguments, never one string
# -Extra: the test's own arguments, passed after Godot's "--". -Lead: the run is inside a quiet window of this script's caller.
# -Window: in a window, for a failure to be looked at: each failing check saves what the screen shows in F:\Galhack test\fails (owner,
#   17 Dec). Replay the failure's own --seed and --type with it.
# Each run plays the world the queue gives it (godot-q.ps1): a fresh seed on the next kind, unless -Extra names its own.

param(
    [string]$Project = "prototypes/slice",
    [string]$Scene = "res://tests/StartTest.tscn",
    [string[]]$Extra = @(),
    [switch]$Lead,
    [switch]$Window
)

. "$PSScriptRoot\env.ps1"
$pause = Join-Path $queueState "pause"; $told = $false
while (-not $Lead -and (Test-Path $pause)) { if (-not $told) { Write-Host "queue: paused; holding the build until the pause lifts..."; $told = $true }; Start-Sleep -Seconds 5 }

$path = Join-Path $root $Project
$csproj = Get-ChildItem -Path $path -Filter *.csproj | Select-Object -First 1
dotnet build $csproj.FullName -nologo -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }

# The scene's .args sidecar (extra Godot arguments), as test-all.ps1 reads it, so a scene runs one way.
$argsFile = Join-Path $path (($Scene -replace '^res://', '') -replace '\.tscn$', '.args')
$godotExtra = @()
if (Test-Path $argsFile) { $godotExtra = (Get-Content $argsFile -Raw).Trim() -split '\s+' }
$env:GALHACK_FAIL_SHOTS = ""
if ($Window) {
    $env:GALHACK_FAIL_SHOTS = "F:/Galhack test/fails/{0}-{1}" -f [IO.Path]::GetFileNameWithoutExtension($Scene), (Get-Date -Format "MMdd-HHmmss")
    New-Item -ItemType Directory -Force -Path $env:GALHACK_FAIL_SHOTS | Out-Null
    $godotExtra += @("--resolution", "1280x720")
    Write-Host "pictures of what fails: $env:GALHACK_FAIL_SHOTS"
}
& (Join-Path $PSScriptRoot "godot-q.ps1") -Console -Headless:(-not $Window) -Lead:$Lead -After $Extra @godotExtra --path $path $Scene
exit $LASTEXITCODE
