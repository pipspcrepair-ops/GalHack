# Builds every prototype and runs all of its headless test scenes. Exits non-zero if any fail.
# A headless test scene is any prototypes/<name>/tests/*Test.tscn or *Probe.tscn. Sidecar files beside a scene:
#   *.args    extra Godot arguments for that scene only (e.g. "--fixed-fps 60")
#   *.manual  skips the scene (its first line says why)
#   *.passes  one extra pass per line, each with that line as the test's own arguments (after "--"), e.g. RulesTest's
#             "--start=star" (the plain pass always runs)
#   *.quiet   timing checks that fail under machine load: the scene runs in the pool like any other; gate.ps1 reruns it with -Quiet
#             when the pool run has a failure it does not know
# Every Godot run goes through the machine-wide queue (godot-q.ps1: at most 4 at once, owner 22 Nov); the scenes run up to 4 at once
# (jobs), their output kept whole and in the same order in the log. A batch gives way: with other worktrees running or waiting
# it starts fewer, down to 2 at a time (Get-Width, looked at before each scene). A full run never adds a
# fifth, and waits while a pause is up. The full output is also written to -Log, as UTF-8.
# Each run's end is logged as "RESULT <label> exit <code>" (gate.ps1 reads the log). -Only: just those scene names, for proof and
# confirmation runs (a merge gate runs them all). A scene past $env:GODOT_Q_TIMEOUT (godot-q.ps1) fails with exit 124.
# -Quiet: only the .quiet scenes among them, one at a time inside a quiet window (quiet.ps1).
# Worlds (T1.15): a batch is a fresh cycle of the kinds (env.ps1: one Step-Kinds as it starts), its runs given the list in order from
# there (--type; the queue adds each a fresh --seed), so no kind repeats until all have run. Each result names the world its run played
# (its first "world: seed N, kind" line), logged as "WORLD <label> on <kind>, seed <N>", and the batch ends with its table of scene by
# kind, also written beside the log (-worlds.md). A scene that names no world is logged by the seed it rolled from and the kind it was
# given (its "(run seed N" line: Rolls prints it). -Replay: a batch's log whose runs this one plays again, each on its world or seed there.
#   .\tools\test-all.ps1 [-Log path] [-Only SceneName,...] [-Quiet] [-Replay log]
param([string]$Log = "", [string[]]$Only = @(), [switch]$Quiet, [string]$Replay = "")

. "$PSScriptRoot\env.ps1"
. "$PSScriptRoot\quiet.ps1"
. "$PSScriptRoot\build.ps1"
$queue = Join-Path $PSScriptRoot "godot-q.ps1"
if (-not $Log) { $Log = Join-Path $env:TEMP ("test-all-" + (Get-Date -Format "yyyyMMdd-HHmmss") + ".log") }
Write-Host "Log: $Log"
$failed = @()
$ran = 0
$kinds = Get-Kinds
$table = @()   # the batch's runs: label, the kind it played, ok or FAIL

# How many scenes this batch may have going now: the 4 slots less one for each other worktree that runs or waits for a run, and never
# under $least. A worktree holds its turn's lock (godot-q.ps1: "..._Tree_<folder>") from when it asks till its run ends, so the lock
# is there only while it wants a slot. (Another batch's runs are not counted: two batches share the slots as they come.)
$others = @(git -C $root worktree list --porcelain | Where-Object { $_ -like 'worktree *' } | ForEach-Object { (Split-Path -Leaf $_.Substring(9)) -replace '[^A-Za-z0-9_-]', '_' } |
    Where-Object { $_ -ne ((Split-Path -Leaf $root) -replace '[^A-Za-z0-9_-]', '_') } | Select-Object -Unique)
function Get-Width([int]$most, [int]$least = 2) {
    if ($most -le $least) { return $most }
    $asking = 0
    foreach ($tree in $others) {
        $lock = $null
        if ([System.Threading.Mutex]::TryOpenExisting("Global\GalHackQ2_Tree_$tree", [ref]$lock)) { $asking++; $lock.Dispose() }
    }
    [math]::Max($least, $most - $asking)
}

# Runs work items, at most $width at once (each through the queue, whose slots keep the machine-wide cap of 4), and reports them in
# the order given, each one's output whole in the log. -Lead inside a quiet window. One item: a scene's pass (the plain one, then
# each pass its .passes file lists).
function Invoke-Work($items, [int]$width, [switch]$Lead) {
    $body = {
        param($queue, $lead, $i)
        $user = @($i.User); $extra = @($i.Extra)
        $o = @(& $queue -Console -Headless -Wide -Lead:$lead -After $user @extra --path $i.Proto.FullName $i.Res 2>&1)
        $o
        "EXIT:$(if ($null -eq $LASTEXITCODE) { 125 } else { $LASTEXITCODE })"   # 125: the queue never ran Godot
    }
    $jobs = @{}; $next = 0; $flush = 0
    while ($flush -lt $items.Count) {
        while ($next -lt $items.Count -and @($jobs.Values | Where-Object { $_.State -eq 'Running' }).Count -lt (Get-Width $width)) {
            $i = $items[$next]
            $jobs[$next] = Start-Job -ScriptBlock $body -ArgumentList $queue, $Lead.IsPresent, $i
            $next++
        }
        while ($flush -lt $next -and $jobs[$flush].State -in 'Completed', 'Failed', 'Stopped') {
            $i = $items[$flush]
            $out = @(Receive-Job $jobs[$flush] | ForEach-Object { "$_" }); Remove-Job $jobs[$flush]
            # 125: the job never reached the queue' exit line
            $code = 125
            if ($out.Count -and $out[-1] -match '^EXIT:(-?\d+)$') { $code = [int]$Matches[1]; $out = @($out | Select-Object -SkipLast 1) }
            # A crash on another thread as the run ends can lose the race with its exit, which is then the 0 or 1 it asked for: the runtime's own words count.
            if ($code -in 0, 1 -and ($out -match '^Fatal error\.')) { $code = if (($out -join "`n") -match '(?m)^(0x[0-9A-F]{8})\s*$') { [Convert]::ToInt32($Matches[1], 16) } else { -1 } }
            "=== $($i.Label) ===" | Add-Content -Path $Log -Encoding UTF8
            $out | Tee-Utf8 $Log | Out-Null
            $script:ran++
            # The world the run played: its first "world: seed N, kind" line (WorldChoice.Tested prints it), replayed by --seed=N --type=kind.
            $w = $out | Select-String -Pattern '^world: seed (\d+), ([a-z_]+)' | Select-Object -First 1
            $kind = if ($w) { $w.Matches[0].Groups[2].Value } else { "" }
            $rolled = $out | Select-String -Pattern '^\(run seed (\d+):' | Select-Object -First 1
            $on = if ($w) { "on $kind, seed $($w.Matches[0].Groups[1].Value)" } elseif ($rolled) { "on no world it named, rolled from $($rolled.Matches[0].Groups[1].Value) as $($i.Kind)" } else { "on no world it named" }
            if ($w -and $kind -ne $i.Kind) { $on += " (given $($i.Kind): it chose its own world)" }
            "WORLD $($i.Label) $on" | Add-Content -Path $Log -Encoding UTF8
            "RESULT $($i.Label) exit $code" | Add-Content -Path $Log -Encoding UTF8
            $summary = ($out | Select-String -Pattern 'ALL PASSED|FAIL' | Select-Object -Last 1)
            $script:table += [pscustomobject]@{ Label = $i.Label; Kind = $kind; Mark = $(if ($code) { "FAIL" } else { "ok" }) }
            if ($code) {
                Write-Host "FAIL  $($i.Label) (exit $code) $on"
                $out | Select-String -Pattern "FAIL" | Select-Object -First 10 | ForEach-Object { Write-Host "      $_" }
                $script:failed += $i.Label
            } else { Write-Host "PASS  $($i.Label)  passed $on  $summary" }
            $flush++
        }
        Start-Sleep -Seconds 2
    }
}

# House rule: no Kenney assets of any kind. Any file whose path names Kenney, or a Kenney credit,
# fails the gate. (Mentions in prose, like "no Kenney audio is used", are fine.)
$kenneyFiles = @(git -C $root ls-files | Where-Object { $_ -match '(?i)kenney' })
$kenneyCredits = @(Select-String -Path (Join-Path $root "CREDITS.md") -Pattern 'kenney' -SimpleMatch -ErrorAction SilentlyContinue)
if ($kenneyFiles -or $kenneyCredits) {
    Write-Host "FAIL  asset rule: Kenney assets found"
    $kenneyFiles | ForEach-Object { Write-Host "      file: $_" }
    $kenneyCredits | ForEach-Object { Write-Host "      CREDITS.md: $($_.Line.Trim())" }
    $failed += "asset rule (Kenney)"
    "FAIL  asset rule: Kenney assets found", "RESULT asset rule exit 1" | Add-Content -Path $Log -Encoding UTF8
} else {
    Write-Host "PASS  asset rule: no Kenney files or credits"
}

$work = @()
foreach ($proto in Get-ChildItem -Path (Join-Path $root "prototypes") -Directory) {
    $scenes = Get-ChildItem -Path (Join-Path $proto.FullName "tests") -Include *Test.tscn, *Probe.tscn -File -Recurse -ErrorAction SilentlyContinue
    if (-not $scenes) { continue }

    $csproj = Get-ChildItem -Path $proto.FullName -Filter *.csproj | Select-Object -First 1
    Build-Project $csproj.FullName -Quiet
    if ($LASTEXITCODE) {
        Write-Host "BUILD FAILED  $($proto.Name)"
        $failed += "$($proto.Name) (build)"
        continue
    }

    foreach ($scene in $scenes) {
        if ($Only -and $scene.BaseName -notin $Only) { continue }
        $res = "res://tests/" + $scene.Name
        # A *.manual file beside a scene keeps it out of this run (e.g. tests that need a real Steam login).
        if (Test-Path ([IO.Path]::ChangeExtension($scene.FullName, ".manual"))) {
            Write-Host "SKIP  $($proto.Name) $res  (manual: $((Get-Content ([IO.Path]::ChangeExtension($scene.FullName, '.manual')) -TotalCount 1)))"
            continue
        }
        if ($Quiet -and -not (Test-Path ([IO.Path]::ChangeExtension($scene.FullName, ".quiet")))) { continue }
        $argsFile = [IO.Path]::ChangeExtension($scene.FullName, ".args")
        $extra = @()
        if (Test-Path $argsFile) { $extra = (Get-Content $argsFile -Raw).Trim() -split '\s+' }
        $passesFile = [IO.Path]::ChangeExtension($scene.FullName, ".passes")
        $passes = @("")
        if (Test-Path $passesFile) { $passes += @(Get-Content $passesFile | Where-Object { $_.Trim() }) }
        foreach ($pass in $passes) {
            $user = @($pass -split '\s+' | Where-Object { $_ })
            $item = [pscustomobject]@{ Proto = $proto; Res = $res; Extra = $extra; User = $user; Label = "$($proto.Name) $res" + $(if ($user) { " -- $($user -join ' ')" } else { "" }) }
            $work += $item
        }
    }
}

# The batch's kinds: a fresh cycle from the counter's next step, the list in order; a replayed run on its world again.
$again = @{}
if ($Replay) {
    Get-Content $Replay -Encoding UTF8 | ForEach-Object {
        if ($_ -match '^WORLD (.*) on ([a-z_]+), seed (\d+)') { $again[$Matches[1]] = @("--type=$($Matches[2])", "--seed=$($Matches[3])") }
        elseif ($_ -match '^WORLD (.*) on no world it named, rolled from (\d+) as (\w+)') { $again[$Matches[1]] = @("--type=$($Matches[3])", "--seed=$($Matches[2])") }
    }
}
$first = Step-Kinds
for ($k = 0; $k -lt $work.Count; $k++) {
    $i = $work[$k]
    $i | Add-Member Kind $kinds[($first + $k) % $kinds.Count]
    if ($again.ContainsKey($i.Label)) { $i.User = @($i.User) + $again[$i.Label]; $i.Kind = $again[$i.Label][0] -replace '^--type=', '' }
    elseif (-not @($i.User -match '^--(type|planet)(=|$)').Count) { $i.User = @($i.User) + "--type=$($i.Kind)" }
}

if ($Quiet) {
    Enter-Quiet -Tag "test-all"
    try { Invoke-Work $work 1 -Lead }
    finally { Exit-Quiet }
} else { Invoke-Work $work 4 }

# The batch's table of scene by kind: where each run played, so the kinds a scene (and the batch) missed show as gaps.
if ($table) {
    $md = @(("| scene | " + ($kinds -join " | ") + " | other |"), (("|---" * ($kinds.Count + 2)) + "|"))
    foreach ($t in $table) {
        $cells = @($kinds | ForEach-Object { if ($_ -eq $t.Kind) { $t.Mark } else { "" } })
        $other = if (-not $t.Kind) { "no world, $($t.Mark)" } elseif ($kinds -notcontains $t.Kind) { "$($t.Kind), $($t.Mark)" } else { "" }
        $md += "| $($t.Label -replace '^(\S+) res://tests/(\w+)\.tscn', '$1 $2') | " + ($cells -join " | ") + " | $other |"
    }
    $missed = @($kinds | Where-Object { @($table.Kind) -notcontains $_ })
    $md += "", "kinds played: $($kinds.Count - $missed.Count) of $($kinds.Count)$(if ($missed) { "; not played: $($missed -join ', ')" })"
    $tableFile = ($Log -replace '\.log$', '') + "-worlds.md"
    [IO.File]::WriteAllLines($tableFile, [string[]]$md, (New-Object Text.UTF8Encoding($false)))
    Write-Host "`nworlds this batch (also $tableFile):"
    $md | ForEach-Object { Write-Host $_ }
}
"DONE $ran" | Add-Content -Path $Log -Encoding UTF8
if ($failed) {
    Write-Host "`n$($failed.Count) of $ran test scenes failed:"
    $failed | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "`nAll $ran test scenes passed."
exit 0
