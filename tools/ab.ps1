# Same-seed A/B of the moving picture: this branch against a baseline, one seed, both in quiet windows (quietpop.ps1).
# The baseline is test-build's previous position (its reflog's second entry; where the reflog is empty, test-build's first
# parent), built in one persistent worktree that is created once and only ever moved with `checkout --detach`, never removed.
# The seed is random each run and shared by both sides: a fixed seed lives only inside an A/B.
#   .\tools\ab.ps1                       # owner's settings, the whole route
#   .\tools\ab.ps1 -Baseline <sha> -Only <routes> -Extra --live
param(
    [string]$Baseline = "",
    [string]$BaselineTree = "G:\GalHack-wt\baseline",
    [long]$Seed = (Get-Random -Minimum 1 -Maximum 2000000000),
    [string]$Only = "",
    [string[]]$Extra = @(),
    [string]$Settings = (Join-Path $PSScriptRoot "owner-settings.cfg")
)

. "$PSScriptRoot\env.ps1"
if (-not $Baseline) {
    $log = @(git -C $root reflog show test-build --format=%H)
    $Baseline = if ($log.Count -ge 2) { $log[1] } else { (git -C $root rev-parse "test-build^1") }
}
$Baseline = (git -C $root rev-parse "$Baseline^{commit}")
if (-not (Test-Path $BaselineTree)) {
    git -C $root worktree add --detach $BaselineTree $Baseline | Out-Null
    cmd /c mklink /J "$BaselineTree\.tools" "$($tools)" | Out-Null
} elseif ((git -C $BaselineTree rev-parse HEAD) -ne $Baseline) {
    git -C $BaselineTree checkout --detach $Baseline | Out-Null
}
Write-Host "A/B: seed $Seed, baseline $($Baseline.Substring(0, 8)) in $BaselineTree, branch $((git -C $root rev-parse --short HEAD))"

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$logs = @{}
$codes = @{}
foreach ($side in @(@("baseline", $BaselineTree), @("branch", $root))) {
    $logs[$side[0]] = Join-Path $env:TEMP "ab-$($side[0])-$stamp.log"
    & (Join-Path $PSScriptRoot "quietpop.ps1") -Tree $side[1] -Tag "ab-$($side[0])" -Seed $Seed -Only $Only -Extra $Extra -Settings $Settings -Log $logs[$side[0]]
    $codes[$side[0]] = $LASTEXITCODE
}
Write-Host "`nA/B on seed $Seed (limits are the gate's; compare the per-route lines in the logs):"
foreach ($k in "baseline", "branch") { Write-Host ("  {0,-9} exit {1}  {2}" -f $k, $codes[$k], $logs[$k]) }
exit [int]($codes["branch"] -ne 0)
