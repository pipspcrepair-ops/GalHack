# The quiet frame check (the moving picture): PopRoute --check=1 in a quiet window, as the owner plays (his settings, vsync on).
# Takes the "lead" pause (quiet.ps1), waits until no Godot runs, runs the check, and lifts the pause when done, even on failure.
# Needs a screen: PopRoute is windowed. Exits with the check's code. The log is UTF-8.
#   .\tools\quietpop.ps1                              # this tree, a random seed, the owner's settings
#   .\tools\quietpop.ps1 -Extra --live                # the same with wildlife running (every frame check runs quiet and live)
#   .\tools\quietpop.ps1 -Tree G:\GalHack-wt\baseline -Seed 123 -Tag baseline    # one side of a same-seed A/B (see ab.ps1)
# -Tree: the worktree to run (its prototypes/slice is built first). -Only: PopRoute's --only=route,route. -Extra: more PopRoute
# arguments, e.g. --minspec=1 or --live. -Settings: the settings file. -Log: where the log goes (default: a stamped file in %TEMP%).
param(
    [string]$Tree = (Split-Path -Parent $PSScriptRoot),
    [string]$Tag = "quietpop",
    [string]$Only = "",
    [long]$Seed = (Get-Random -Minimum 1 -Maximum 2000000000),
    [string]$Type = "",
    [string[]]$Extra = @(),
    [string]$Settings = (Join-Path $PSScriptRoot "owner-settings.cfg"),
    [string]$Log = ""
)

. "$PSScriptRoot\quiet.ps1"
. "$PSScriptRoot\build.ps1"
if (-not $Log) { $Log = Join-Path $env:TEMP ("$Tag-" + (Get-Date -Format "yyyyMMdd-HHmmss") + ".log") }
$project = Join-Path $Tree "prototypes\slice"
$csproj = Get-ChildItem -Path $project -Filter *.csproj | Select-Object -First 1
Build-Project $csproj.FullName -Quiet
if ($LASTEXITCODE) { Write-Host "BUILD FAILED  $Tree"; exit 1 }

$popArgs = @("--check=1", "--settings=$Settings", "--seed=$Seed") + $(if ($Type) { @("--type=$Type") } else { @() }) + $Extra
if ($Only) { $popArgs += "--only=$Only" }
Write-Host "quietpop: $Tag, seed $Seed $Type, log $Log"
$code = 1
Enter-Quiet -Tag $Tag
try {
    $out = @(& (Join-Path $PSScriptRoot "godot-q.ps1") -Console -Lead -After $popArgs --path $project res://tests/PopRoute.tscn 2>&1 | Tee-Utf8 $Log)
    $code = $LASTEXITCODE
    $out | Select-String -Pattern 'ALL PASSED|CHECK\(S\) FAILED|FAIL' | Select-Object -Last 12 | ForEach-Object { Write-Host $_ }
}
finally { Exit-Quiet }
Write-Host "quietpop: exit $code, log $Log"
exit $code
