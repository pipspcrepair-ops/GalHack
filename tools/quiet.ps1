# A quiet window: nothing else runs on the machine while frames or timings are measured. Dot-source it:  . .\tools\quiet.ps1
#   Enter-Quiet -Tag name   writes the "lead" pause (an exclusive file: waits while any other pause, the owner's or another
#                           lead's, is up, never bypassing it), then waits until no Godot process is running.
#   Exit-Quiet              lifts the pause, only if it is this one's. Call it in a finally.
. "$PSScriptRoot\env.ps1"
$script:quietFile = Join-Path $queueState "pause"
$script:quietMine = $false

function Enter-Quiet([string]$Tag = "quiet") {
    $told = $false
    while (-not $script:quietMine) {
        try {
            $f = [IO.File]::Open($script:quietFile, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
            $b = [Text.Encoding]::UTF8.GetBytes("lead $Tag pid $PID`n"); $f.Write($b, 0, $b.Length); $f.Dispose()
            $script:quietMine = $true
        } catch [IO.IOException] {
            if (-not $told) { Write-Host "quiet: another pause is up ($((Get-Content $script:quietFile -ErrorAction SilentlyContinue | Select-Object -First 1))); waiting, not bypassing it..."; $told = $true }
            Start-Sleep -Seconds 5
        }
    }
    $told = $false
    $waited = [System.Diagnostics.Stopwatch]::StartNew()
    while ($left = @(Get-Process -Name "Godot*" -ErrorAction SilentlyContinue)) {
        if (-not $told) { Write-Host "quiet: pause is up; waiting for every Godot run to end..."; $told = $true }
        # With $env:GODOT_Q_TIMEOUT (the gate's), a Godot that never ends (hung, or someone's) fails the step instead of holding it forever.
        if ($env:GODOT_Q_TIMEOUT -and $waited.Elapsed.TotalSeconds -gt [double]$env:GODOT_Q_TIMEOUT) {
            Exit-Quiet
            Write-Host "FAIL  no quiet window after $env:GODOT_Q_TIMEOUT s: Godot still running, PIDs $(($left | ForEach-Object Id) -join ','). Owner: stop them."
            exit 1
        }
        Start-Sleep -Seconds 5
    }
    Set-Content -Path (Join-Path $queueState "quiet-last") -Value (Get-Date -Format "o")
    Write-Host "quiet: the machine is quiet ($Tag)"
}

function Exit-Quiet {
    if ($script:quietMine) { Remove-Item $script:quietFile -Force -ErrorAction SilentlyContinue; $script:quietMine = $false; Write-Host "quiet: pause lifted" }
}
