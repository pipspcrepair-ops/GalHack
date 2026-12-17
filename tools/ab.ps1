# Same-seed A/B of the moving picture: this branch against a baseline, one seed, both in quiet windows (quietpop.ps1).
# The baseline is test-build's tip (or its first parent, when HEAD is test-build's tip itself; its reflog is empty), built in one persistent worktree that is created once and only ever moved with `checkout --detach`, never removed.
# The seed is random each run and the kind the next of the kinds (T1.15), both shared by both sides: a fixed world lives only inside an A/B.
#   .\tools\ab.ps1                       # owner's settings, the whole route
#   .\tools\ab.ps1 -Baseline <sha> -Only <routes> -Extra --live
param(
    [string]$Baseline = "",
    [string]$BaselineTree = "G:\GalHack-wt\baseline",
    [long]$Seed = (Get-Random -Minimum 1 -Maximum 2000000000),
    [string]$Type = "",
    [string]$Only = "",
    [string[]]$Extra = @(),
    [string]$Settings = (Join-Path $PSScriptRoot "owner-settings.cfg")
)

. "$PSScriptRoot\env.ps1"
if (-not $Type) { $kinds = Get-Kinds; $Type = $kinds[(Step-Kinds) % $kinds.Count] }
if (-not $Baseline) {
    $tip = git -C $root rev-parse test-build
    $Baseline = if ((git -C $root rev-parse HEAD) -eq $tip) { git -C $root rev-parse "test-build^1" } else { $tip }
}
$Baseline = (git -C $root rev-parse "$Baseline^{commit}")
if (-not (Test-Path $BaselineTree)) {
    git -C $root worktree add --detach $BaselineTree $Baseline | Out-Null
    cmd /c mklink /J "$BaselineTree\.tools" "$($tools)" | Out-Null
} elseif ((git -C $BaselineTree rev-parse HEAD) -ne $Baseline) {
    git -C $BaselineTree checkout --detach $Baseline | Out-Null
}
Write-Host "A/B: seed $Seed on $Type, baseline $($Baseline.Substring(0, 8)) in $BaselineTree, branch $((git -C $root rev-parse --short HEAD))"

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$logs = @{}
$codes = @{}
foreach ($side in @(@("baseline", $BaselineTree), @("branch", $root))) {
    $logs[$side[0]] = Join-Path $env:TEMP "ab-$($side[0])-$stamp.log"
    & (Join-Path $PSScriptRoot "quietpop.ps1") -Tree $side[1] -Tag "ab-$($side[0])" -Seed $Seed -Type $Type -Only $Only -Extra $Extra -Settings $Settings -Log $logs[$side[0]]
    $codes[$side[0]] = $LASTEXITCODE
}
Write-Host "`nA/B on seed $Seed, $Type (limits are the gate's; compare the per-route lines in the logs):"
foreach ($k in "baseline", "branch") { Write-Host ("  {0,-9} exit {1}  {2}" -f $k, $codes[$k], $logs[$k]) }
exit [int]($codes["branch"] -ne 0)
