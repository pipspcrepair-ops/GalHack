# One recorded flight for the vision check (T7.17, #814): tests/CaptureRoute.tscn flown windowed at the owner's settings, every frame
# written by Godot's Movie Maker into F:\Galhack test\<route>-<kind>-<seed>\ (owner, 3 Dec: snapshots and captures go there; outside every
# repo, frames are never committed).
# The movie starts with the engine, so the setup's frames are deleted afterwards: what is kept is the flight's (the scene prints its range).
#   .\tools\capture.ps1 -Route place            # a fresh seed on the next kind (the queue's, T1.15)
#   .\tools\capture.ps1 -Route world -Seed 123 -Type canyon  # replay one
#   .\tools\capture.ps1 -Route place -Fps 240   # every frame the owner's 240 Hz screen draws: physics steps at 60 a second, so three
#                                               # in four frames are interpolated between steps (T7.17: what slides in from the origin)
#   .\tools\capture.ps1 -Route shots -Out "F:\Galhack test\sweep-1" [-Seed N -Type K]   # the framed shots of one world (no movie)
param(
    [Parameter(Mandatory)][ValidateSet("place", "world", "shots")][string]$Route,
    [string]$Seed = "",
    [string]$Type = "",
    [string]$Out = "F:\Galhack test",
    [string]$Settings = "",
    [ValidateRange(1, 1000)][int]$Fps = 60
)

. "$PSScriptRoot\env.ps1"
if (-not $Settings) { $Settings = Join-Path $PSScriptRoot "owner-settings.cfg" }
$project = Join-Path $root "prototypes\slice"
# (Runs started together build together: a build another one holds is tried again.)
foreach ($try in 1..4) {
    dotnet build (Join-Path $project "Slice.csproj") -nologo -v q | Out-Null
    if (-not $LASTEXITCODE) { break }
    if ($try -eq 4) { Write-Host "BUILD FAILED"; exit 1 }
    Start-Sleep -Seconds (3 + (Get-Random -Maximum 8))
}

# Movie Maker records at the project's window size, whatever --resolution says: project.godot's ".movie" sizes (Godot's movie feature tag) give it the owner's 1920 x 1080.

# The scene's own watchdog is wall-clock minutes; a frame takes as long to draw and save at any rate, so it grows with the rate.
$sceneArgs = @("--route=$Route", "--settings=$Settings", "--limit=$([Math]::Ceiling(60 * [Math]::Max(1, $Fps / 60)))")
if ($Seed) { $sceneArgs += "--seed=$Seed" }
if ($Type) { $sceneArgs += "--type=$Type" }
$movie = $Route -ne "shots"
$godot = @("--fixed-fps", "$Fps", "--resolution", "1920x1080")
if ($movie) {
    $dir = Join-Path $Out ("$Route-run-" + (Get-Date -Format "HHmmss") + "-" + (Get-Random))
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $godot = @("--write-movie", ($dir.Replace([string][char]92, "/") + "/f.png")) + $godot
} else { $sceneArgs += "--out=$Out" }

$log = @(& (Join-Path $PSScriptRoot "godot-q.ps1") -Console -Wide -After $sceneArgs @godot --path $project res://tests/CaptureRoute.tscn 2>&1 | ForEach-Object { "$_" })
$code = $LASTEXITCODE
([regex]::Matches(($log -join "`n"), 'CAPTURE[^\r\n]{0,400}|FAIL[^\r\n]{0,300}|TIMEOUT[^\r\n]{0,300}') | ForEach-Object { $_.Value }) | ForEach-Object { Write-Host $_ }
if (-not $movie) { exit $code }

$start = $log | Select-String -Pattern 'CAPTURE start frame (\d+) seed (\d+), ([a-z_]+)' | Select-Object -Last 1
$end = $log | Select-String -Pattern 'CAPTURE end frames (\d+) first (\d+) last (\d+)' | Select-Object -Last 1
if (-not $start -or -not $end) { Write-Host "capture: no flight was recorded (exit $code); frames left in $dir"; exit 1 }
$seedUsed = $start.Matches[0].Groups[2].Value; $kindUsed = $start.Matches[0].Groups[3].Value
$first = [long]$end.Matches[0].Groups[2].Value; $last = [long]$end.Matches[0].Groups[3].Value
Get-ChildItem $dir -Filter "f*.png" | Where-Object { $_.BaseName -match '^f(\d+)$' -and (([long]$Matches[1] -lt $first) -or ([long]$Matches[1] -gt $last)) } | Remove-Item
$final = Join-Path $Out "$Route-$kindUsed-$seedUsed"
if (Test-Path $final) { $final += "-" + (Get-Date -Format "HHmmss") }
Rename-Item $dir $final
$files = Get-ChildItem $final -Filter "f*.png"
$head = (Get-Content (($files | Select-Object -First 1).FullName) -Encoding Byte -TotalCount 24)
$dims = "{0}x{1}" -f ([int]$head[18] * 256 + $head[19]), ([int]$head[22] * 256 + $head[23])
$mean = ($files | Measure-Object Length -Average).Average / 1MB
Write-Host ("capture: {0} {7} seed {1}: {2} frames, {3:N1} GB, {4}, {5} px, {6:N2} MB a frame" -f $Route, $seedUsed, $files.Count, (($files | Measure-Object Length -Sum).Sum / 1GB), $final, $dims, $mean, $kindUsed)
exit $code
