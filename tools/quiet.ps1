# A quiet window: nothing else runs on the machine while frames or timings are measured. Dot-source it:  . .\tools\quiet.ps1
#   Enter-Quiet -Tag name   writes the "lead" pause (an exclusive file: waits while any other pause, the owner's or another
#                           lead's, is up, never bypassing it), then waits until no Godot process is running: at most
#                           $env:GODOT_Q_TIMEOUT s, else 1200 s (longer than any test may run), then it lifts its pause and
#                           fails with the PIDs still running, so a hung Godot never holds the machine.
#                           Then it waits, at most two minutes, for whatever else is at work (a build that was already going, a
#                           script) to leave all but two cores alone, and says what is still at it if it doesn't.
#   Exit-Quiet              lifts the pause, only if it is this one's, and prints which programs worked during the window and how
#                           many cores each took on average, so a figure is never compared without its load. Call it in a finally.
. "$PSScriptRoot\env.ps1"
$script:quietFile = Join-Path $queueState "pause"
$script:quietMine = $false
$script:quietLine = ""

# Processor seconds so far of every program that can be read, by process.
function Get-Work {
    $at = @{}
    foreach ($p in Get-Process) { if ($null -ne $p.CPU) { $at["$($p.Id) $($p.ProcessName)"] = $p.CPU } }
    $at
}

# Cores each program took on average between two readings, the most first.
function Compare-Work($Before, $After, [double]$Seconds) {
    $by = @{}
    foreach ($k in $After.Keys) {
        $used = $After[$k] - $(if ($Before.ContainsKey($k)) { $Before[$k] } else { 0 })
        $name = ($k -split ' ', 2)[1]
        $by[$name] = $used / $Seconds + $(if ($by.ContainsKey($name)) { $by[$name] } else { 0 })
    }
    @($by.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { [pscustomobject]@{ Name = $_.Key; Cores = $_.Value } })
}

function Format-Work($Work) {
    $most = @($Work | Where-Object { $_.Cores -ge 0.1 } | Select-Object -First 5 | ForEach-Object { "$($_.Name) $($_.Cores.ToString('F1', [Globalization.CultureInfo]::InvariantCulture))" })
    if ($most.Count) { $most -join ', ' } else { 'nothing over 0.1' }
}

# Reads every 5 s who is at work, till this window's pause is gone, and keeps the sum in quiet-work: a build that starts and ends inside the
# window is seen too. Godot isn't in it (that is what is measured); the powershell that runs the window is.
function Watch-Quiet([string]$Line) {
    $sum = @{}; $was = Get-Work; $clock = [System.Diagnostics.Stopwatch]::StartNew(); $last = 0.0
    while ((Get-Content $script:quietFile -TotalCount 1 -ErrorAction SilentlyContinue) -eq $Line) {
        Start-Sleep -Seconds 5
        $now = Get-Work; $at = $clock.Elapsed.TotalSeconds
        foreach ($w in Compare-Work $was $now ($at - $last)) {
            if ($w.Name -like 'Godot*' -or $w.Cores -le 0) { continue }
            $sum[$w.Name] = $w.Cores * ($at - $last) + $(if ($sum.ContainsKey($w.Name)) { $sum[$w.Name] } else { 0 })
        }
        ($was, $last) = ($now, $at)
        $most = @($sum.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { [pscustomobject]@{ Name = $_.Key; Cores = $_.Value / $at } })
        Set-Content -Path (Join-Path $queueState "quiet-work") -Value "$(([double]($most | Measure-Object Cores -Sum).Sum).ToString('F1', [Globalization.CultureInfo]::InvariantCulture)) cores on average over $([int]$at) s ($(Format-Work $most))"
    }
}

$script:quietWatch = $null

function Enter-Quiet([string]$Tag = "quiet") {
    $told = $false
    while (-not $script:quietMine) {
        try {
            $f = [IO.File]::Open($script:quietFile, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
            $script:quietLine = "lead $Tag pid $PID"; $b = [Text.Encoding]::UTF8.GetBytes("$script:quietLine`n"); $f.Write($b, 0, $b.Length); $f.Dispose()
            $script:quietMine = $true
        } catch [IO.IOException] {
            if (-not $told) { Write-Host "quiet: another pause is up ($((Get-Content $script:quietFile -ErrorAction SilentlyContinue | Select-Object -First 1))); waiting, not bypassing it..."; $told = $true }
            Start-Sleep -Seconds 5
        }
    }
    $told = $false
    $waited = [System.Diagnostics.Stopwatch]::StartNew()
    $limit = if ($env:GODOT_Q_TIMEOUT) { [double]$env:GODOT_Q_TIMEOUT } else { 1200 }
    while ($left = @(Get-Process -Name "Godot*" -ErrorAction SilentlyContinue)) {
        if (-not $told) { Write-Host "quiet: pause is up; waiting for every Godot run to end..."; $told = $true }
        # A Godot that never ends (hung, or someone's) fails the step instead of holding the machine forever (30 Nov: one did).
        if ($waited.Elapsed.TotalSeconds -gt $limit) {
            Exit-Quiet
            Write-Host "FAIL  no quiet window after $limit s: Godot still running, PIDs $(($left | ForEach-Object Id) -join ','). Owner: stop them."
            exit 1
        }
        Start-Sleep -Seconds 5
    }
    # Builds and scripts hold no slot of the queue: one already going would share the machine with what is measured (23 Dec: 6 cores of one did).
    $told = $false
    $waited = [System.Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $was = Get-Work; $clock = [System.Diagnostics.Stopwatch]::StartNew()
        Start-Sleep -Seconds 4
        $work = Compare-Work $was (Get-Work) $clock.Elapsed.TotalSeconds
        $cores = ($work | Measure-Object Cores -Sum).Sum
        if ($cores -le 2) { break }
        if ($waited.Elapsed.TotalSeconds -gt 120) { Write-Host "quiet: NOT QUIET, going on all the same: other programs still take $($cores.ToString('F1')) cores ($(Format-Work $work))"; break }
        if (-not $told) { Write-Host "quiet: no Godot is left; waiting for other work to end ($(Format-Work $work))..."; $told = $true }
    }
    Remove-Item (Join-Path $queueState "quiet-work") -ErrorAction SilentlyContinue
    $script:quietWatch = Start-Job -ArgumentList $PSScriptRoot, $script:quietLine { param($Tools, $Line) . (Join-Path $Tools "quiet.ps1"); Watch-Quiet $Line }
    Set-Content -Path (Join-Path $queueState "quiet-last") -Value (Get-Date -Format "o")
    Write-Host "quiet: the machine is quiet ($Tag)"
}

function Exit-Quiet {
    if ($script:quietWatch) {
        Write-Host "quiet: other programs took $(Get-Content (Join-Path $queueState "quiet-work") -TotalCount 1 -ErrorAction SilentlyContinue)"
        Stop-Job $script:quietWatch; Remove-Job $script:quietWatch -Force
        $script:quietWatch = $null
    }
    # Only its own pause: if the file now holds another (the owner's, or a new lead's after this one's was cleared), it stays.
    if ($script:quietMine -and (Get-Content $script:quietFile -TotalCount 1 -ErrorAction SilentlyContinue) -eq $script:quietLine) {
        Remove-Item $script:quietFile -Force -ErrorAction SilentlyContinue; Write-Host "quiet: pause lifted"
    }
    $script:quietMine = $false
}
