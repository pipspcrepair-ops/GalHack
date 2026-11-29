# Runs Godot through a machine-wide queue, always with sound off (--audio-driver Dummy).
# - At most $Slots Godot runs at once across every worktree and agent (owner, 22 Nov: a max of 4). The file "one" in the queue
#   state folder ($queueState, see env.ps1) means one at a time (the owner is gaming).
# - Fair: each worktree runs one Godot at a time, so an agent that queues five runs can't take every slot.
# - The file "pause" in the state folder holds every new run back (the owner needs the machine, or a quiet window is measuring
#   frames); runs already going finish. -Lead is for the one who wrote a "lead" pause (quiet.ps1): its own runs pass it.
# Every lock is a named mutex, so one held by a process that dies is freed automatically.
#   .\tools\godot-q.ps1 [-Console] [-Headless] [-Lead] [-After <test args>] <godot args...>
param(
    [switch]$Console,
    [switch]$Headless,
    [switch]$Lead,
    [Parameter()][string[]]$After = @(),   # test arguments, passed after "--"; named only, so it never swallows --path
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$Rest
)

. "$PSScriptRoot\env.ps1"
$exe = if ($Console) { $GodotConsole } else { $GodotEditor }
$godotArgs = @("--audio-driver", "Dummy")
if ($Headless) { $godotArgs += "--headless" }
if ($Rest) { $godotArgs += $Rest }
if ($After) { $godotArgs += @("--") + $After }

function Take([string]$name) {
    $m = New-Object System.Threading.Mutex($false, $name)
    $got = $false
    try { $got = $m.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $got = $true }
    if ($got) { return $m }
    $m.Dispose(); return $null
}

$tree = (Split-Path -Leaf $root) -replace '[^A-Za-z0-9_-]', '_'
$Slots = if (Test-Path (Join-Path $queueState "one")) { 1 } else { 4 }
# Lock names carry a generation ("Q2"): wrappers started before 13 Nov 05:10 held the old names while hung runs
# from the scrambled-argument window sat on them, so new runs use fresh names and never wait behind them.
$gen = "GalHackQ2"
$names = @(0..($Slots - 1) | ForEach-Object { "Global\$($gen)_Slot$_" })

$waited = [System.Diagnostics.Stopwatch]::StartNew()
Write-Host "queue: waiting for this worktree's turn ($tree), then one of $Slots Godot slots..."
$own = $null; $slot = $null
$pause = Join-Path $queueState "pause"; $told = $false
while (-not $slot) {
    if (-not $Lead -and (Test-Path $pause)) {
        if (-not $told) { Write-Host "queue: paused; waiting for the pause to lift..."; $told = $true }
        Start-Sleep -Seconds 5; continue
    }
    if (-not $own) { $own = Take "Global\$($gen)_Tree_$tree" }
    if ($own) { foreach ($n in $names) { if (-not $slot) { $slot = Take $n } } }
    if (-not $slot) { Start-Sleep -Seconds 3 }
}
Write-Host ("queue: got a slot after {0:N0} s" -f $waited.Elapsed.TotalSeconds)
try {
    & $exe @godotArgs
    $code = $LASTEXITCODE
}
finally {
    $slot.ReleaseMutex(); $slot.Dispose()
    $own.ReleaseMutex(); $own.Dispose()
}
exit $code
