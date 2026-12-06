# A CPU load that isn't Godot, for a run whose pacing is to be disturbed (T1.11's tick-for-tick proof): -Threads spinning runspaces,
# pinned to -Affinity's cores, for -Seconds at most. It stops itself: at its deadline, when the process -Parent is gone, or when
# -StopFile appears. It never takes a queue slot and never outlives the run that started it.
#   powershell -NoProfile -File tools\busy-load.ps1 -Seconds 600 -Threads 4 -Affinity 0x55 -Parent <pid> -StopFile <path>
param([int]$Seconds = 300, [int]$Threads = 4, [long]$Affinity = 0x55, [int]$Parent = 0, [string]$StopFile = "")

$me = [Diagnostics.Process]::GetCurrentProcess()
$me.ProcessorAffinity = [IntPtr]$Affinity
$end = [DateTime]::UtcNow.AddSeconds($Seconds)
$pool = [runspacefactory]::CreateRunspacePool(1, $Threads)
$pool.Open()
$spin = { param($end) $x = 0; while ([DateTime]::UtcNow -lt $end) { for ($i = 0; $i -lt 200000; $i++) { $x = $x + $i } } }
$jobs = foreach ($n in 1..$Threads) {
    $ps = [powershell]::Create()
    $ps.RunspacePool = $pool
    [void]$ps.AddScript($spin).AddArgument($end)
    @{ PS = $ps; Handle = $ps.BeginInvoke() }
}
while ([DateTime]::UtcNow -lt $end) {
    if ($Parent -and -not (Get-Process -Id $Parent -ErrorAction SilentlyContinue)) { break }
    if ($StopFile -and (Test-Path $StopFile)) { break }
    Start-Sleep -Milliseconds 250
}
foreach ($j in $jobs) { $j.PS.Stop(); $j.PS.Dispose() }
$pool.Close()
