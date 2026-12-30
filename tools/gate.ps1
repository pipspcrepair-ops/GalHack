# The one scripted merge gate (T0.5), run on the branch. Stops at the first step that fails.
#   .\tools\gate.ps1 -Only A,B       the per-merge QUICK gate: steps 1 to 3, the scenes being the ones named (the task's proof scenes,
#                                   picked by the reviewer). Each step's time and the total are printed; past 15 minutes it says
#                                   "OVER BUDGET" (not a fail: trim the list next time).
#   .\tools\gate.ps1 -Full          steps 1 to 4 with every scene. Only when the owner asks; nothing calls it.
#   1. Diff scan: the lines this branch adds against main (origin/main: the local main moves only when the main checkout is updated), for ARCHITECTURE.md section 10's patterns (below). Every hit is
#      printed and fails the gate unless the reviewer accepts it by id (-Accept id,id); accepted hits are echoed. Then the test bar
#      (test-bar.ps1, T1.15) on the branch's test diff, its hits accepted the same way. Then test-dice.ps1 (U1): every roll in every
#      project's tests comes from the run's seed. Then start-identity.ps1 (F66): no code
#      outside the tests asks whether a world or system is the start, but for its allow-list.
#   2. Rebuild every project's csproj, so a stale DLL can't fake a result.
#   3. test-all.ps1 (up to 4 scenes at once through the queue, each on the batch's next kind, a .quiet scene that fails there rerun
#      alone in a quiet window on the same world), each scene under a hard timeout. Every FAIL line must match an entry in known-failures.tsv for its scene; an unlisted FAIL line
#      fails the gate, even in a listed scene. A scene past its timeout fails and its Godot PID is printed (nothing is killed).
#   4. (-Full) ab.ps1, quiet and once --live: only a frame check that fails on the branch and passes on the baseline (main's
#      tip) on the same seed is a regression, and it fails the gate only if a second run on a fresh seed shows it again.
# known-failures.tsv, tab-separated: scene ("<project> <SceneName>"), a regex matched against the FAIL line (stable text, not the
# numbers, and without the "FAIL" in front), the cause, the owner (a T task, or "outside the root fixes" plus its playtest-list.md
# entry). A line "EXIT n" stands for a scene that ended with that exit code: 1 with no FAIL line, or any code but 0 and 1 (a crash; it must be listed even when its FAIL lines are). The owner takes an entry off when
# the fix lands.
#   .\tools\gate.ps1 [-Full] [-Accept id,...] [-Only SceneName,...] [-SceneTimeout s] [-FrameTimeout s]
param(
    [string[]]$Accept = @(),
    [switch]$Full,
    [string[]]$Only = @(),
    [int]$SceneTimeout = $(if ($Full) { 3600 } else { 900 }),   # every scene fits well inside 900 s with 4 at once (T0.3); the quick gate's whole budget is 15
    [int]$FrameTimeout = 2400    # one side of the A/B takes about 13 minutes
)

. "$PSScriptRoot\build.ps1"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$gateLog = Join-Path $env:TEMP "gate-$stamp.log"
$testLog = Join-Path $env:TEMP "gate-$stamp-tests.log"
$utf8 = New-Object Text.UTF8Encoding($false)
function Say($t) { Write-Host $t; [IO.File]::AppendAllText($gateLog, "$t`n", $utf8) }
$clock = [Diagnostics.Stopwatch]::StartNew(); $stepAt = 0
function Step($name) { $t = $script:clock.Elapsed.TotalSeconds; Say ("  [{0}: {1:N0} s]" -f $name, ($t - $script:stepAt)); $script:stepAt = $t }
function Total { $m = $script:clock.Elapsed.TotalMinutes; $x = "total {0:N1} min" -f $m; if (-not $Full -and $m -gt 15) { $x += ", OVER BUDGET {0:N1} minutes: the reviewer trims the scene list" -f $m }; $x }
# The gate's own time limit for a run goes when it does: whatever its caller starts next in the same process has its own.
$timeoutBefore = $env:GODOT_Q_TIMEOUT
function Exit-Gate([int]$code) { $env:GODOT_Q_TIMEOUT = $timeoutBefore; exit $code }
function Stop-Gate($why) { Say "`nGATE FAILED: $why ($(Total))"; Say "log: $gateLog"; Exit-Gate 1 }
Say "gate: branch $(git -C $root rev-parse --abbrev-ref HEAD) at $(git -C $root rev-parse --short HEAD), log $gateLog"
foreach ($n in $Only) { if (-not (Get-ChildItem (Join-Path $root "prototypes\*\tests\$n.tscn") -ErrorAction SilentlyContinue)) { Stop-Gate "-Only $n names no scene" } }
if (-not $Full -and -not $Only) { Say "no scenes named: scan and build only" }

# ---- 1. diff scan -------------------------------------------------------------------------------------------------------
$base = git -C $root merge-base origin/main HEAD
if (-not $base) { Stop-Gate "no origin/main to compare this branch with" }
$worlds = 'SurfaceZone|OrbitZone|Zone|World\w*'
$rules = @(
    @{ n = "readonly-world"; re = "\breadonly\s+(?:$worlds)\b";                    say = "a readonly world field (a world is held by its thing's one World field, set by Attach)" },
    @{ n = "game-surface";   re = '\bGame\.Surface\b';                              say = "Game.Surface outside the world manager" },
    @{ n = "game-zone";      re = '\bGame\.Zone\b';                                 say = "Game.Zone in simulation code (the local view's world only)" },
    @{ n = "game-survivor";  re = '\bGame\.Survivor\b';                             say = "Game.Survivor in simulation code (use the sleeper acted for)" },
    @{ n = "world-subscribe"; re = '(?i)\b\w*(?:zone|world|surface)\w*\.\w+\s*\+=';  say = "+= on a world outside Attach" },
    @{ n = "system-null-cond"; re = '\b(?:Weather|Wildlife|Places|Planet|Climate|Sky|Fauna|Zone|Surface|World)\w*\?\.'; say = "?. on a system (a missing system throws)" },
    @{ n = "archetype-reader"; re = '^(?!\s*//).*(?:\bArchetype\.\w|\.Archetype\b)';     say = "a new Archetype reader (each rebuild job deletes its own; none are added)" },
    @{ n = "world3d-query";  re = '\bGetWorld3D\s*\(';                              say = "a direct GetWorld3D() query (go through the world's WorldQuery)" },
    @{ n = "string-id";      re = '(?i)\b\w*(?:id|name|key|kind)\w*\s*[!=]=\s*"|"\s*[!=]=\s*\w*(?:id|name|key|kind)\b|\b\w*(?:id|name|key)\w*\.(?:StartsWith|EndsWith|Contains)\s*\("'; say = "an ID, name or key string compared to decide behaviour" },
    @{ n = "static-state";   re = '^\s*(?:public |private |internal |protected )?static\s+(?!readonly\b|class\b|void\b|extern\b|partial\b|async\b|implicit\b|explicit\b)[^(=;]*?\s\w+\s*(?:=(?!>)|;)|\bstatic\s+readonly\s+(?:\w+\.)*(?:Dictionary|List|HashSet|Queue|Stack|ConcurrentDictionary|ConcurrentBag|Array)\b'; say = "a new static holding state" }
)
$hits = @()
$diff = @(git -C $root diff -U0 --no-color $base -- '*.cs' '*.gdshader')
$file = $null; $line = 0
foreach ($d in $diff) {
    if ($d -match '^\+\+\+ b/(.*)$') { $file = $Matches[1]; continue }
    if ($d -eq '+++ /dev/null') { $file = $null; continue }
    if ($d -match '^@@ -\S+ \+(\d+)') { $line = [int]$Matches[1]; continue }
    if ($d.StartsWith("+") -and -not $d.StartsWith("+++") -and $file) {
        $text = $d.Substring(1); $n = $line++
        if ($file -match '(^|/)(tests|Testing)/') { continue }   # test code (scenes and shared\Testing) may hold per-run state
        if ($file.EndsWith(".gdshader")) {
            # Moving vertices from CAMERA_POSITION_WORLD in a shadow-casting shader: in the shadow pass that is the light's eye.
            if ($text -notmatch 'CAMERA_POSITION_WORLD') { continue }
            $all = [IO.File]::ReadAllLines((Join-Path $root $file))
            if ($all -match 'render_mode[^;]*shadows_disabled') { continue }
            $fn = ""
            for ($i = $n - 1; $i -ge 0; $i--) { if ($all[$i] -match '^\s*void\s+(\w+)\s*\(') { $fn = $Matches[1]; break } }
            if ($fn -eq "vertex") { $hits += @{ n = "shader-camera-vertex"; f = $file; l = $n; t = $text; say = "CAMERA_POSITION_WORLD in vertex() of a shadow-casting shader" } }
            continue
        }
        $code = ($text -replace '//.*$', '')
        foreach ($r in $rules) {
            if ($code -notmatch $r.re) { continue }
            if ($r.n -eq "world-subscribe") {
                # An Attach method is where registrations belong: find the method this line is in.
                $all = [IO.File]::ReadAllLines((Join-Path $root $file)); $m = ""
                for ($i = $n - 1; $i -ge 0; $i--) { if ($all[$i] -match '^\s*(?:(?:public|private|internal|protected|static|override|virtual|async)\s+)+[\w<>\[\],.?]+\s+(\w+)\s*\(') { $m = $Matches[1]; break } }
                if ($m -match 'Attach') { continue }
            }
            $hits += @{ n = $r.n; f = $file; l = $n; t = $text; say = $r.say }
        }
    }
}
$sha = [Security.Cryptography.SHA1]::Create()
$bad = 0
foreach ($h in $hits) {
    $h.id = "$($h.n)-" + (($sha.ComputeHash($utf8.GetBytes("$($h.f)|$($h.t.Trim())"))[0..2] | ForEach-Object { $_.ToString("x2") }) -join "")
    if ($Accept -contains $h.id) { Say ("  ACCEPTED {0}  {1}:{2}  {3}" -f $h.id, $h.f, $h.l, $h.t.Trim()) }
    else { $bad++; Say ("  HIT      {0}  {1}:{2}  {3}`n           {4}" -f $h.id, $h.f, $h.l, $h.t.Trim(), $h.say) }
}
if ($bad) { Stop-Gate "$bad diff-scan hit(s) not accepted (a reviewer accepts one by id: -Accept <id>)" }
Say "PASS  diff scan against main ($($hits.Count) hit(s), all accepted)"
& (Join-Path $PSScriptRoot "test-bar.ps1") -Base $base -Accept $Accept *>&1 | ForEach-Object { Say "$_" }
if ($LASTEXITCODE) { Stop-Gate "the test bar refuses the branch's test diff (a reviewer accepts a false hit by id: -Accept <id>)" }
Say "PASS  test bar"
& (Join-Path $PSScriptRoot "test-dice.ps1") *>&1 | ForEach-Object { Say "$_" }
if ($LASTEXITCODE) { Stop-Gate "a test rolls dice of its own, so its seed can't replay it (Rolls.Of, shared\Testing\Rolls.cs; tools\test-dice.ps1)" }
& (Join-Path $PSScriptRoot "start-identity.ps1") *>&1 | ForEach-Object { Say "$_" }
if ($LASTEXITCODE) { Stop-Gate "code outside the tests asks whether a world or system is the start (F66: tools\start-identity.ps1 -List shows every read)" }
$layers = Join-Path $root "prototypes\poi-generator\tools\layers_from_doc.py"
& python $layers --check *>&1 | ForEach-Object { Say "$_" }
if ($LASTEXITCODE) { Stop-Gate "data\world-layers.txt isn't the docs branch's world-layers.md (T2.13b: regenerate it with python prototypes\poi-generator\tools\layers_from_doc.py)" }
Say "PASS  world layers rebuilt from the doc"
Step "scan"

# ---- 2. rebuild every project --------------------------------------------------------------------------------------------
$pause = Join-Path $queueState "pause"; $told = $false
while (Test-Path $pause) { if (-not $told) { Say "queue: paused; holding the builds until the pause lifts..."; $told = $true }; Start-Sleep -Seconds 5 }
foreach ($proj in Get-ChildItem -Path (Join-Path $root "prototypes") -Filter *.csproj -Recurse) {
    Build-Project $proj.FullName -Quiet
    if ($LASTEXITCODE) { Stop-Gate "BUILD FAILED  $($proj.Name)" }
}
Say "PASS  every project builds"; Step "build"

# ---- 3. the test suites against the known failures -----------------------------------------------------------------------
$known = @(Get-Content (Join-Path $PSScriptRoot "known-failures.tsv") -Encoding UTF8 | Where-Object { $_.Trim() -and -not $_.StartsWith("#") } | ForEach-Object {
    $c = $_ -split "`t"; [pscustomobject]@{ Scene = $c[0]; Pattern = $c[1]; Cause = $c[2]; Owner = $c[3]; Used = 0 } })
$env:GODOT_Q_TIMEOUT = $SceneTimeout

# One run's log as label -> exit, FAIL lines, timeout flag.
function Read-Results($log) {
    $lines = @(Get-Content $log -Encoding UTF8 | ForEach-Object { $_ -replace "`0", '' })
    if (-not ($lines -match '^DONE \d+')) { Stop-Gate "test-all did not finish (see $log)" }
    $r = @{}; $cur = $null
    foreach ($l in $lines) {
        if ($l -match '^=== (.*) ===$') { $cur = $Matches[1]; $r[$cur] = @{ exit = 0; fails = @(); timeout = $false }; continue }
        if ($l -match '^RESULT (.*) exit (-?\d+)$') {
            $k = $Matches[1]; if (-not $r.ContainsKey($k)) { $r[$k] = @{ exit = 0; fails = @(); timeout = $false } }
            $r[$k].exit = [int]$Matches[2]; $cur = $null; continue
        }
        if (-not $cur) { if ($l -match '^FAIL\s+asset rule') { $r["asset rule"] = @{ exit = 1; fails = @($l); timeout = $false } }; continue }
        if ($l -match '^TIMEOUT:') { $r[$cur].timeout = $true; $r[$cur].fails += $l; continue }
        if ($l -match '^MEMORY:') { $r[$cur].fails += $l; continue }
        if ($l -cmatch '\bFAIL\b' -and $l -notmatch '^\s*(ok|PASS)\b') { $r[$cur].fails += $l.Trim() -replace '^FAIL:?\s+', '' }
    }
    $r
}

# Every failing line of every failing scene against the known list: the lines on no entry, as "label : line". A timeout is never known.
function Get-Unlisted($results) {
    $known | ForEach-Object { $_.Used = 0 }
    foreach ($label in $results.Keys) {
        $r = $results[$label]
        if ($r.exit -eq 0 -and -not $r.timeout -and -not $r.fails) { continue }   # a FAIL line counts even when the scene exits 0
        $script:failScenes++
        $key = if ($label -match '^(\S+) res://tests/(\w+)\.tscn') { "$($Matches[1]) $($Matches[2])" } else { $label }
        $fails = @($r.fails); if (-not $fails -or $r.exit -notin 0, 1) { $fails += "EXIT $($r.exit)" }   # tests quit 0 or 1: any other exit is a crash, listed only as "EXIT n"
        foreach ($f in ($fails | Select-Object -Unique)) {
            $e = $null
            if (-not $r.timeout) { $e = $known | Where-Object { $_.Scene -eq $key -and $f -match $_.Pattern } | Select-Object -First 1 }
            if ($e) { $e.Used++ } else { "$label : $f" }
        }
    }
}

$unlisted = @(); $failScenes = 0; $onlyQuiet = @(); $seen = @()
if ($Full -or $Only) {
    $testArgs = @{ Log = $testLog }; if (-not $Full) { $testArgs.Only = $Only }
    Say "tests: $(if ($Full) { 'every scene' } else { 'those scenes' }), $SceneTimeout s each, through the queue; log $testLog"
    & (Join-Path $PSScriptRoot "test-all.ps1") @testArgs *>&1 | ForEach-Object { Say "$_" }
    $results = Read-Results $testLog
    $seen = @($results.Keys | ForEach-Object { $_ -replace '^(\S+) res://tests/(\w+)\.tscn.*$', '$1 $2' })
    $unlisted = @(Get-Unlisted $results)
    # A .quiet scene with a failure the list doesn't know is rerun once, alone, in a quiet window, and that run is judged instead.
    # The checks that failed only in the pool are listed, so a flaky functional check stays visible.
    $again = @($unlisted | ForEach-Object { ($_ -split ' : ')[0] } | Select-Object -Unique | Where-Object {
        $_ -match '^(\S+) res://tests/(\w+)\.tscn' -and (Test-Path (Join-Path $root "prototypes\$($Matches[1])\tests\$($Matches[2]).quiet")) })
    if ($again) {
        $names = @($again | ForEach-Object { $_ -replace '^\S+ res://tests/(\w+)\.tscn.*$', '$1' } | Select-Object -Unique)
        $quietLog = $testLog -replace '\.log$', '-quiet.log'
        Say "tests: $($names -join ', ') failed in the pool with something the list doesn't know; rerunning alone in a quiet window, each on its world"
        & (Join-Path $PSScriptRoot "test-all.ps1") -Only $names -Quiet -Log $quietLog -Replay $testLog *>&1 | ForEach-Object { Say "$_" }
        foreach ($kv in (Read-Results $quietLog).GetEnumerator()) {
            if (-not $results.ContainsKey($kv.Key)) { continue }
            $now = @($kv.Value.fails | ForEach-Object { $_ -replace '\d+(\.\d+)?', '#' })
            $onlyQuiet += @($results[$kv.Key].fails | Where-Object { $now -notcontains ($_ -replace '\d+(\.\d+)?', '#') } | ForEach-Object { "$($kv.Key) : $_" })
            $results[$kv.Key] = $kv.Value
        }
        $failScenes = 0; $unlisted = @(Get-Unlisted $results)
    }
}
if ($onlyQuiet) { Say "passed only when quiet (failed in the pool, passed alone in a quiet window):"; $onlyQuiet | ForEach-Object { Say "  $_" } }
Say "tests: $failScenes scene(s) failed, $(@($known | Where-Object Used).Count) known failure entries seen"
$known | Where-Object { -not $_.Used -and $seen -contains $_.Scene } | ForEach-Object { Say "  note: known failure no longer seen: $($_.Scene) /$($_.Pattern)/ (owner $($_.Owner)); its owner can take it off" }
if ($unlisted) { $unlisted | ForEach-Object { Say "UNLISTED  $_" }; Stop-Gate "$($unlisted.Count) failure line(s) not on the known-failure list" }
Say "PASS  tests: every failure is on the known-failure list"; Step "tests"

if (-not $Full) { Say "`nQUICK GATE PASSED ($(Total)). log: $gateLog"; Exit-Gate 0 }

# ---- 4. (-Full) the frame check against the baseline -----------------------------------------------------------------------------
# A check's identity is its FAIL line with the numbers taken out; a regression is one the branch fails and the baseline doesn't.
$env:GODOT_Q_TIMEOUT = $FrameTimeout
function Get-Fails($path, $code) {
    $f = @(Get-Content $path -Encoding UTF8 | Where-Object { $_ -match '^\s*FAIL\s' } | ForEach-Object { ($_.Trim() -replace '\d+(\.\d+)?', '#') })
    if (-not $f -and $code) { $f = @("EXIT $code") }
    $f | Select-Object -Unique
}
function Invoke-Ab([string[]]$extra) {
    $abArgs = @{}; if ($extra) { $abArgs.Extra = $extra }
    & (Join-Path $PSScriptRoot "ab.ps1") @abArgs *>&1 | Tee-Utf8 $gateLog | Tee-Object -Variable out | Out-Host
    $res = @{}
    foreach ($side in "baseline", "branch") {
        $m = $out | Select-String -Pattern "^\s+$side\s+exit (-?\d+)\s+(\S+)" | Select-Object -Last 1
        if (-not $m) { Stop-Gate "A/B printed no $side result" }
        $res[$side] = @(Get-Fails $m.Matches[0].Groups[2].Value ([int]$m.Matches[0].Groups[1].Value))
        # A side that failed without a FAIL line never ran its check (no screen, no quiet window, a build): nothing to compare.
        if ($res[$side] -match '^EXIT') { Stop-Gate "the frame check could not run on the $side ($($res[$side] -join ', '))" }
    }
    ,@($res.branch | Where-Object { $res.baseline -notcontains $_ })
}
foreach ($mode in @(@("quiet", @()), @("live", @("--live")))) {
    Say "frames ($($mode[0])): same-seed A/B against main's tip"
    $flips = Invoke-Ab $mode[1]
    if ($flips) {
        Say "frames ($($mode[0])): $($flips.Count) check(s) fail on the branch and pass on the baseline; confirming on a fresh seed"
        $again = Invoke-Ab $mode[1]
        $flips = @($flips | Where-Object { $again -contains $_ })
    }
    if ($flips) { $flips | ForEach-Object { Say "REGRESSION ($($mode[0]))  $_" }; Stop-Gate "frame regression ($($mode[0])), confirmed on a second seed" }
    Say "PASS  frames ($($mode[0])): no regression against the baseline"
}
Say "`nFULL GATE PASSED ($(Total)). log: $gateLog"
Exit-Gate 0
