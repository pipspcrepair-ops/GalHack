# Runs Godot through a machine-wide queue, always with sound off (--audio-driver Dummy).
# - At most $Slots Godot runs at once across every worktree and agent (owner, 22 Nov: a max of 4). The file "one" in the queue
#   state folder ($queueState, see env.ps1) means one at a time (the owner is gaming).
# - Fair: each worktree runs one Godot at a time, so an agent that queues five runs can't take every slot.  -Wide lifts that for one caller.
# - The file "pause" in the state folder holds every new run back (the owner needs the machine, or a quiet window is measuring
#   frames); runs already going finish. -Lead is for the one who wrote a "lead" pause (quiet.ps1): its own runs pass it.
# - No run starts while 4 or more Godot console processes are alive machine-wide, whoever started them: a hung run still counts
#   toward the 4 after its slot is gone.
# - user:// (APPDATA) is per slot held (.tools-local\appdata-s<n>): no two live runs share it.
# - $env:GODOT_Q_TIMEOUT (seconds; gate.ps1 sets it): a run past it is abandoned, never killed. Its PIDs are printed for the owner
#   and the exit code is 124. Without it a run is waited for as long as it takes.
# - A run that holds 8 GB or more while the machine has under 8 GB of memory free is stopped, and says so (MEMORY:, exit code 125): one
#   took 34 of 64 GB on 30 Dec. Each wrapper looks only at the run it started, by its process id; no other Godot is ever looked at or
#   stopped, so never the owner's game. ($env:GODOT_Q_LEAST_FREE and $env:GODOT_Q_MOST, GB, are for a test of this.)
# - A run that crashes leaves its memory in $env:GODOT_Q_DUMPS (F:\galhack-dumps on the owner's machine; none where that folder isn't),
#   written by .NET as it dies and by nothing else: a crash seen once can then be read (31 Dec). The newest four are kept.
# - Every run plays a world the queue gives it (T1.15): a fresh --seed and the next --type of the kinds (env.ps1: Get-Kinds, Step-Kinds),
#   each added only when the caller named none (a replay names both; test-all.ps1 names each run's kind).
# Every lock is a named mutex, so one held by a process that dies is freed automatically.
#   .\tools\godot-q.ps1 [-Console] [-Headless] [-Lead] [-After <test args>] <godot args...>
param(
    [switch]$Console,
    [switch]$Headless,
    [switch]$Lead,
    [switch]$Wide,   # this worktree may hold several runs at once (the gate's test-all); the slots still cap them
    [Parameter()][string[]]$After = @(),   # test arguments, passed after "--"; named only, so it never swallows --path
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$Rest
)

. "$PSScriptRoot\env.ps1"
Add-Type -AssemblyName Microsoft.VisualBasic
$ErrorActionPreference = "Stop"   # a run that could not start must not look like a pass (exit 0)
$exe = if ($Console) { $GodotConsole } else { $GodotEditor }
$godotArgs = @("--audio-driver", "Dummy")
if ($Headless) { $godotArgs += "--headless" }
if ($Rest) { $godotArgs += $Rest }
# Several test arguments in one string ('--seed=N,--type=K') are one argument: the run would play a kind the caller didn't name.
$joined = @($After -match ',--')
if ($joined.Count) { throw "godot-q: '$($joined[0])' joins several arguments in one string; pass each on its own: -Extra '--seed=N','--type=K'" }
if (-not @($After -match '^--seed(=|$)').Count) { $After += "--seed=$(New-Seed)" }
if (-not @($After -match '^--(type|planet)(=|$)').Count) { $kinds = Get-Kinds; $After += "--type=$($kinds[(Step-Kinds) % $kinds.Count])" }
Write-Host "queue: the run's world: $(@($After -match '^--(seed|type|planet)') -join ' ')"
$godotArgs += @("--") + $After
# Start-Process joins its arguments with spaces and quotes none, so a path with a space would reach Godot as two arguments
# (a split --write-movie path once hung a run at startup): each argument with whitespace goes quoted, a trailing backslash doubled.
$godotArgs = @($godotArgs | ForEach-Object { if ($_ -match '\s' -and $_ -notmatch '^".*"$') { '"' + ($_ -replace '(\\+)$', '$1$1') + '"' } else { $_ } })

function Take([string]$name) {
    $m = New-Object System.Threading.Mutex($false, $name)
    $got = $false
    try { $got = $m.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $got = $true }
    if ($got) { return $m }
    $m.Dispose(); return $null
}

$tree = (Split-Path -Leaf $root) -replace '[^A-Za-z0-9_-]', '_'
if ($Wide) { $tree = "$tree-$PID" }
$Slots = if (Test-Path (Join-Path $queueState "one")) { 1 } else { 4 }
# Lock names carry a generation ("Q2"): wrappers started before 13 Nov 05:10 held the old names while hung runs
# from the scrambled-argument window sat on them, so new runs use fresh names and never wait behind them.
$gen = "GalHackQ2"
$names = @(0..($Slots - 1) | ForEach-Object { "Global\$($gen)_Slot$_" })

$waited = [System.Diagnostics.Stopwatch]::StartNew()
Write-Host "queue: waiting for this worktree's turn ($tree), then one of $Slots Godot slots..."
$own = $null; $slot = $null; $full = $false
$pause = Join-Path $queueState "pause"; $told = $false
while (-not $slot) {
    if (-not $Lead -and (Test-Path $pause)) {
        if (-not $told) { Write-Host "queue: paused; waiting for the pause to lift..."; $told = $true }
        Start-Sleep -Seconds 5; continue
    }
    if (-not $own) { $own = Take "Global\$($gen)_Tree_$tree" }
    if ($own -and @(Get-Process -Name "Godot*console*" -ErrorAction SilentlyContinue).Count -ge 4) {
        if (-not $full) { Write-Host "queue: 4 Godot processes are alive (a hung one counts); waiting..."; $full = $true }
        Start-Sleep -Seconds 5; continue
    }
    if ($own) { foreach ($n in $names) { if (-not $slot) { $slot = Take $n; if ($slot) { $slotName = $n } } } }
    if (-not $slot) { Start-Sleep -Seconds 3 }
}
# user:// is per slot, so no two live runs of one project share saves or logs (the slot lock is machine-wide, so this tree is the only one using it).
$env:APPDATA = Join-Path $root (".tools-local\appdata-s" + $slotName.Substring($slotName.Length - 1))
New-Item -ItemType Directory -Force -Path $env:APPDATA | Out-Null
Write-Host ("queue: got a slot after {0:N0} s" -f $waited.Elapsed.TotalSeconds)
# (No space in its path: the program that writes it takes what follows one for another argument, and writes nothing. A caller that set its own keeps it.)
$dumps = if ($env:GODOT_Q_DUMPS) { $env:GODOT_Q_DUMPS } else { "F:\galhack-dumps" }
$keeps = -not $env:DOTNET_DbgEnableMiniDump -and $dumps -notmatch '\s' -and (Test-Path $dumps)
if ($keeps) { $env:DOTNET_DbgEnableMiniDump = "1"; $env:DOTNET_DbgMiniDumpType = "2"; $env:DOTNET_DbgMiniDumpName = Join-Path $dumps "$tree-%p.dmp" }
try {
    # The run's output goes to files and is echoed as it comes, so an abandoned run keeps its output and is never cut off.
    $o = Join-Path $env:TEMP "q-$PID.out"; $e = Join-Path $env:TEMP "q-$PID.err"
    $p = Start-Process -FilePath $exe -ArgumentList $godotArgs -NoNewWindow -PassThru -RedirectStandardOutput $o -RedirectStandardError $e
    $null = $p.Handle   # Windows PowerShell 5.1 loses a -PassThru process's ExitCode unless its handle is held from the start
    $readers = @($o, $e) | ForEach-Object { New-Object IO.StreamReader((New-Object IO.FileStream($_, 'Open', 'Read', 'ReadWrite')), [Text.Encoding]::UTF8) }
    $limit = if ($env:GODOT_Q_TIMEOUT) { [double]$env:GODOT_Q_TIMEOUT } else { 0 }
    $run = [System.Diagnostics.Stopwatch]::StartNew()
    $timedOut = $false
    $least = if ($env:GODOT_Q_LEAST_FREE) { [double]$env:GODOT_Q_LEAST_FREE } else { 8 }
    $machine = New-Object Microsoft.VisualBasic.Devices.ComputerInfo
    $most = if ($env:GODOT_Q_MOST) { [double]$env:GODOT_Q_MOST } else { 8 }
    $looked = 0.0; $tooBig = $null
    do {
        $done = $p.HasExited
        foreach ($r in $readers) { while ($null -ne ($line = $r.ReadLine())) { $line } }
        if (-not $done) {
            if ($limit -and $run.Elapsed.TotalSeconds -gt $limit) { $timedOut = $true; break }
            if (-not $tooBig -and $run.Elapsed.TotalSeconds - $looked -ge 2) {
                $looked = $run.Elapsed.TotalSeconds
                if ($machine.AvailablePhysicalMemory -lt $least * 1GB) {
                    # The console program and the engine it started: its child, and no older than it (a dead program's id is given out again).
                    $began = $p.StartTime
                    $mine = @($p.Id) + @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.Id)" | Where-Object { $_.CreationDate -ge $began } | ForEach-Object { $_.ProcessId })
                    $holds = (Get-Process -Id $mine -ErrorAction SilentlyContinue | Measure-Object PrivateMemorySize64 -Sum).Sum / 1GB
                    if ($holds -ge $most) {
                        $tooBig = "MEMORY: stopped after {0:N0} s, holding {1:N1} GB with {2:N1} GB free on the machine (a run of {3:N0} GB or more is stopped under {4:N0})." -f $looked, $holds, ($machine.AvailablePhysicalMemory / 1GB), $most, $least
                        Stop-Process -Id $mine -Force -ErrorAction SilentlyContinue
                    }
                }
            }
            Start-Sleep -Milliseconds 100
        }
    } until ($done)
    $readers | ForEach-Object { $_.Dispose() }
    if ($timedOut) {
        $kids = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.Id)" | ForEach-Object { $_.ProcessId })
        "TIMEOUT: still running after {0:N0} s and left alone. Godot console PID {1}, engine PID {2}. Owner: stop them (output: {3})." -f $limit, $p.Id, ($kids -join ','), $o
        $code = 124
    } else {
        $p.WaitForExit(); $code = $p.ExitCode
        if ($tooBig) { $tooBig; $code = 125 }
        Remove-Item $o, $e -Force -ErrorAction SilentlyContinue
    }
}
finally {
    if ($keeps) {
        Remove-Item Env:DOTNET_DbgEnableMiniDump, Env:DOTNET_DbgMiniDumpType, Env:DOTNET_DbgMiniDumpName -ErrorAction SilentlyContinue   # (a caller's next run sets its own)
        Get-ChildItem $dumps -Filter "*.dmp" | Sort-Object LastWriteTime -Descending | Select-Object -Skip 4 | Remove-Item -Force -ErrorAction SilentlyContinue
    }
    $slot.ReleaseMutex(); $slot.Dispose()
    $own.ReleaseMutex(); $own.Dispose()
}
exit $code
