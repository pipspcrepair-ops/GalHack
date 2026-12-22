# The test bar at merge (T1.15; root-fix-tasks.md "A test counts only if"; ARCHITECTURE.md 9, "No silent pass" and "Seeds stay random"):
# one check, run by gate.ps1 on the branch's test diff (the lines it adds in prototypes/*/tests against main, or -Base). It refuses
# the merge unless every new or changed check (an added line calling Check) is listed, in one of the branch's commit messages, with its
# red run and its 5 runs on 5 kinds, one line a check (a line covers every added check whose call holds its text):
#   Bar: <Scene> "<part of the check's text>" red <kind> <seed> <how: the planted break, or the commit it failed on before the fix>; green <kind> <seed>, <kind> <seed>, <kind> <seed>, <kind> <seed>, <kind> <seed>
# and it refuses these in the diff (each printed with an id; the reviewer accepts a false hit by it, gate.ps1 -Accept id):
#   guaranteed  a check that can't fail: a constant, a count >= 0, or a bound the tested code states itself (the compared member's doc
#               says "at most", "never more than"... the very limit it is compared with)
#   skip-print  a print where a check is skipped: in the else of an if that checks, or one saying a case wasn't judged
#   if-check    a check inside an if with no else that fails: when its situation doesn't come up nothing fails (roll again, then fail)
#   world-pin   a test choosing its own world (WorldChoice.Fresh, new WorldChoice, an archetype or variant set or rolled, --type or a
#               seed in a sidecar): every test plays WorldChoice.Tested, the world the queue gives its run
#   own-quit    a test ending through the engine's own quit: what is thrown after its summary leaves its exit code at 0 (Backstop.Quit)
#   .\tools\test-bar.ps1 [-Base ref] [-Head ref] [-Accept id,...]
param([string]$Base = "", [string]$Head = "HEAD", [string[]]$Accept = @())

. "$PSScriptRoot\env.ps1"
if (-not $Base) { $Base = git -C $root merge-base origin/main $Head }
$kinds = Get-Kinds
$utf8 = New-Object Text.UTF8Encoding($false)
$sha = [Security.Cryptography.SHA1]::Create()
$files = @{}
function Lines($f) { if (-not $files.ContainsKey($f)) { $files[$f] = @(git -C $root show "${Head}:$f") }; $files[$f] }
function Indent($t) { $t.Length - $t.TrimStart().Length }
function Code($t) { ($t -replace '\s+//\s.*$', '').TrimEnd() }
$hits = @()
function Hit($rule, $f, $n, $text, $say) { $script:hits += @{ n = $rule; f = $f; l = $n; t = $text; say = $say } }

# The call that starts on line i: its lines until the brackets close (8 at most), joined.
function Call($all, $i) {
    $t = ""; $depth = 0
    for ($k = $i; $k -lt [Math]::Min($all.Count, $i + 8); $k++) {
        $t += " " + $all[$k].Trim()
        $depth += ([regex]::Matches($all[$k], '\(')).Count - ([regex]::Matches($all[$k], '\)')).Count
        if ($depth -le 0) { break }
    }
    $t
}

# The line that opens the construct line i sits in: the nearest line above it indented less, past a lone "{".
function Header($all, $i) {
    $in = Indent $all[$i]
    for ($k = $i - 1; $k -ge 0; $k--) {
        $c = Code $all[$k]
        if (-not $c.Trim() -or $c.Trim().StartsWith("//")) { continue }
        if ((Indent $all[$k]) -lt $in) { if ($c.Trim() -eq "{" -and $k -gt 0) { return $k - 1 }; return $k }
    }
    -1
}

# Whether the way past the if opened on line h checks too, so nothing is skipped: an else (at its own indent, after its body) that fails
# or checks, or a body that leaves (return, yield break, continue, break) with a check after it in its block, the implicit else.
function OtherwiseChecks($all, $h) {
    $in = Indent $all[$h]; $then = Code $all[$h]
    for ($k = $h + 1; $k -lt $all.Count; $k++) {
        $c = (Code $all[$k]).Trim()
        if (-not $c -or $c.StartsWith("//") -or (Indent $all[$k]) -gt $in -or ($c -in "{", "}" -and (Indent $all[$k]) -eq $in)) { $then += " " + $c; continue }
        if (-not $c.StartsWith("else")) {
            if ($then -cnotmatch '\b(return|yield\s+break|continue|break)\s*;') { return $false }
            for ($j = $k; $j -lt $all.Count -and (-not (Code $all[$j]).Trim() -or (Indent $all[$j]) -ge $in); $j++) { if ((Code $all[$j]) -cmatch '\bCheck\s*\(\s*(?!false\b)') { return $true } }
            return $false
        }
        $body = $c
        for ($j = $k + 1; $j -lt $all.Count -and (-not (Code $all[$j]).Trim() -or (Indent $all[$j]) -gt $in -or (Code $all[$j]).Trim() -in "{", "}"); $j++) { $body += " " + $all[$j] }
        if ($c -cnotmatch '^else\s+if\b') { return $body -cmatch '\bFail\s*\(|\bCheck\s*\(' }
        $k = $j - 1
    }
    $false
}

# Whether the construct opened on line h is a loop whose end is followed (within 12 lines, at its indent) by a Fail: the re-roll form.
function RerollFails($all, $h) {
    if ($h -lt 0 -or (Code $all[$h]).Trim() -cnotmatch '^(for|foreach|while|do)\b') { return $false }
    $in = Indent $all[$h]; $past = $false
    for ($k = $h + 1; $k -lt [Math]::Min($all.Count, $h + 200); $k++) {
        $c = (Code $all[$k]).Trim()
        if (-not $c) { continue }
        if (-not $past) { if ((Indent $all[$k]) -le $in -and $c -ne "{" -and $c -ne "}") { $past = $true; $stop = $k + 12 } else { continue } }
        if ($k -gt $stop) { return $false }
        if ($c -cmatch '\bFail\s*\(') { return $true }
    }
    $false
}

# A member's own doc (the /// lines above where non-test code declares it).
function DocOf($member) {
    $docs = @()
    foreach ($g in @(git -C $root grep -n -P "\b(public|internal)\b[^=;(]*\b$member\b\s*(\{|=>|;|=)" $Head -- '*.cs' ':!*/tests/*')) {
        if ($g -notmatch '^[^:]+:(.+?):(\d+):') { continue }
        $all = Lines $Matches[1]; $at = [int]$Matches[2] - 1
        for ($k = $at - 1; $k -ge [Math]::Max(0, $at - 6) -and $all[$k].Trim().StartsWith("///"); $k--) { $docs += $all[$k] }
    }
    $docs -join " "
}

# ---- The diff --------------------------------------------------------------------------------------------------------------
$added = @()
$file = $null; $line = 0
foreach ($d in @(git -C $root diff -U0 --no-color $Base $Head -- 'prototypes/*/tests/*')) {
    if ($d -match '^\+\+\+ b/(.*)$') { $file = $Matches[1]; continue }
    if ($d -eq '+++ /dev/null') { $file = $null; continue }
    if ($d -match '^@@ -\S+ \+(\d+)') { $line = [int]$Matches[1]; continue }
    if ($d.StartsWith("+") -and -not $d.StartsWith("+++") -and $file) { $added += @{ f = $file; n = $line; t = $d.Substring(1) }; $line++ }
}

$checks = @()
foreach ($a in $added) {
    $f = $a.f; $text = $a.t; $c = Code $text
    if ($f -match '\.(args|passes)$') {
        if ($c -match '--(type|planet|variant|airless|lava|seed)\b') { Hit "world-pin" $f $a.n $text "a sidecar chooses the run's world (the queue gives every run its seed and kind)" }
        continue
    }
    if ($f -notmatch '\.cs$' -or $c.Trim().StartsWith("//")) { continue }
    if ($c -cmatch '\bWorldChoice\.Fresh\s*\(|\bnew\s+(Slice\.Game\.)?WorldChoice\s*\(|\bwith\s*\{[^}]*\b(Archetype|Variant)\s*=|PlanetSpec\.Roll\s*\([^;]*\bArchetype\.[A-Z]|"--(type|planet|variant)\b') {
        Hit "world-pin" $f $a.n $text "a test chooses its own world (it plays WorldChoice.Tested, the world the queue gives the run, or rolls more of its kind from it: Rerolls)"
    }
    if ($c -match '\bGetTree\(\)\??\.Quit\s*\(') { Hit "own-quit" $f $a.n $text "a test ends through the engine's own quit (Backstop.Quit, which ends a run that threw with 1)" }
    $all = Lines $f; $i = $a.n - 1
    if ($c -cmatch '\bGD\.Print\w*\s*\(') {
        $prev = ""; for ($k = $i - 1; $k -ge 0 -and -not $prev; $k--) { $prev = (Code $all[$k]).Trim() }
        if ($c -match '(?i)not judged|not checked|not tested|nothing to (judge|check|test)|\bskipp(ed|ing)\b|can.t (judge|check|test)|\buntested\b|that case not') {
            Hit "skip-print" $f $a.n $text "a print where a check is skipped (roll again for the situation, then fail)"
        } elseif ($c.Trim() -cmatch '^else\b' -and $prev -cmatch '\bCheck\s*\(') {
            Hit "skip-print" $f $a.n $text "a print in the else of a check: when the check is skipped nothing fails (roll again, then fail)"
        }
    }
    if ($c -cnotmatch '(?:(?<![\w.])|\bChecks\.)Check\s*\(' -or $c -cmatch '\bCheck\s*\(\s*false\s*,') { continue }   # Check(false, ...) is a Fail
    $call = Call $all $i
    $checks += @{ f = $f; n = $a.n; t = $text; call = $call }
    # guaranteed: the condition, its first argument
    $cond = ""; $at = $call.IndexOf("Check"); $at = $call.IndexOf("(", $at) + 1; $depth = 0
    for ($k = $at; $k -lt $call.Length; $k++) { $ch = $call[$k]; if ($ch -in '(', '[', '{') { $depth++ } elseif ($ch -in ')', ']', '}') { if ($depth -eq 0) { break }; $depth-- } elseif ($ch -eq ',' -and $depth -eq 0) { break }; $cond += $ch }
    $cond = $cond.Trim()
    if ($cond -match '^(true|!\s*false)$' -or $cond -match '\.(Count|Length)(\(\))?\s*>=\s*0$') {
        Hit "guaranteed" $f $a.n $text "a check that can't fail ($cond)"
    } elseif ($cond -match '^!?([\w.]+?)\s*(<=|<|>=|>)\s*([\w.]+)$') {
        $left = ($Matches[1] -split '\.')[-1]; $right = ($Matches[3] -split '\.')[-1]
        $doc = if ($left -match '^[A-Z]') { DocOf $left } else { "" }
        if ($doc -match "\b$right\b" -and $doc -match '(?i)\bat most\b|never more than|no more than|never exceeds|\bat least\b|never less than|never fewer than') {
            Hit "guaranteed" $f $a.n $text "a check the tested code guarantees: $left's own doc bounds it by $right"
        }
    }
    # if-check: in the body of an if, on its line or under it, with no else that fails and no re-roll loop round it that fails
    $h = -1
    $m = [regex]::Match($c, '\b(?:else\s+)?if\s*\(')
    if ($m.Success -and $m.Index -lt $c.IndexOf("Check")) {
        $depth = 0; $close = -1
        for ($k = $m.Index + $m.Length - 1; $k -lt $c.Length; $k++) { if ($c[$k] -eq '(') { $depth++ } elseif ($c[$k] -eq ')') { $depth--; if ($depth -eq 0) { $close = $k; break } } }
        if ($close -ge 0 -and $close -lt $c.IndexOf("Check")) { $h = $i }
    } else {
        $up = Header $all $i
        if ($up -ge 0 -and (Code $all[$up]).Trim() -cmatch '^(else\s+)?if\s*\(') { $h = $up }
    }
    if ($h -ge 0 -and $call -cnotmatch '\belse\b.*\b(Fail|Check)\s*\(' -and -not (OtherwiseChecks $all $h) -and -not (RerollFails $all (Header $all $h))) {
        Hit "if-check" $f $a.n $text "a check inside an if: skipped when its situation doesn't come up (roll again till it does, else fail)"
    }
}

# ---- Every new or changed check lists its red run and its 5 runs on 5 kinds ------------------------------------------------
$bars = @()
foreach ($l in @(git -C $root log --format=%B "$Base..$Head")) {
    if ($l -notmatch '^\s*Bar:') { continue }
    if ($l -notmatch '^\s*Bar:\s*(\w+)\s+"(.+?)"\s+red\s+([a-z_]+)\s+(\d+)\s+(\S.*?);\s*green\s+(.+)$') { Hit "bar-format" "commit message" 0 $l.Trim() 'not: Bar: <Scene> "<text>" red <kind> <seed> <how>; green <kind> <seed>, ... (5)'; continue }
    $bar = @{ scene = $Matches[1]; text = $Matches[2]; red = $Matches[3]; line = $l.Trim() }
    $green = @([regex]::Matches($Matches[6], '([a-z_]+)\s+(\d+)') | ForEach-Object { @{ kind = $_.Groups[1].Value; seed = $_.Groups[2].Value } })
    $bad = @(@($bar.red) + @($green | ForEach-Object { $_.kind }) | Where-Object { $kinds -notcontains $_ })
    $distinct = @($green | ForEach-Object { $_.kind } | Select-Object -Unique).Count
    if ($bad) { Hit "bar-format" "commit message" 0 $bar.line "names $($bad -join ', '), not kinds (one of $($kinds -join ', '))"; continue }
    if ($distinct -lt 5) { Hit "bar-format" "commit message" 0 $bar.line "its green runs cover $distinct kinds, not 5"; continue }
    $bars += $bar
}
foreach ($k in $checks) {
    $scene = [IO.Path]::GetFileName($k.f) -replace '\..*$', ''
    if (-not @($bars | Where-Object { $_.scene -eq $scene -and $k.call.Contains($_.text) }).Count) {
        Hit "unlisted" $k.f $k.n $k.t "a new or changed check with no Bar line (its red run and its 5 runs on 5 kinds) in the branch's commit messages"
    }
}

$bad = 0
foreach ($h in $hits) {
    $h.id = "$($h.n)-" + (($sha.ComputeHash($utf8.GetBytes("$($h.f)|$($h.t.Trim())"))[0..2] | ForEach-Object { $_.ToString("x2") }) -join "")
    if ($Accept -contains $h.id) { Write-Host ("  ACCEPTED {0}  {1}:{2}  {3}" -f $h.id, $h.f, $h.l, $h.t.Trim()) }
    else { $bad++; Write-Host ("  HIT      {0}  {1}:{2}  {3}`n           {4}" -f $h.id, $h.f, $h.l, $h.t.Trim(), $h.say) }
}
$listed = $checks.Count - @($hits | Where-Object { $_.n -eq "unlisted" }).Count
Write-Host ("test bar: {0} added test lines, {1} new or changed checks ({2} listed with their red run and 5 kinds), {3} hit(s), {4} not accepted" -f $added.Count, $checks.Count, $listed, $hits.Count, $bad)
exit [int]($bad -gt 0)
