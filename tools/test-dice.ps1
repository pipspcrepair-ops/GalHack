# A test run rolls one die, its seed (shared\Testing\Rolls.cs: Rolls.Seed, printed as it is read), and every other roll in it comes from
# that seed (Rolls.Of("a use's name"), Rolls.From(a world's seed)), so running a failed seed again does the same thing (U1). This names
# every roll in the tests that doesn't: file and line, over the whole tree (prototypes\*\tests and shared\Testing), not a branch's diff.
# Run by gate.ps1's scan. No Godot; a few seconds.
#   unseeded       new Random(), Random.Shared, a Random declared or set with new()
#   engine-dice    GD.Randf and its kin, GD.Randomize, a RandomNumberGenerator given no Seed where it is made
#   system-dice    Guid.NewGuid, Path.GetRandomFileName, the crypto dice's own draws
#   clock-seed     a Random, an Rng, a Hash or a seed made from the time, or from HashCode.Combine (which differs from process to process)
#   game-dice      a world the game rolls afresh: WorldChoice.FreshSeed(), WorldChoice.Fresh(kind) with no seed
# What it can't see: a target-typed new() passed straight to a call, a string's GetHashCode() as a seed (string or number, the text is the
# same), dice inside the game's own code, and dice drawn on several threads or once a drawn frame (their order varies).
#   .\tools\test-dice.ps1
. "$PSScriptRoot\env.ps1"

# The only rolls that may stay: file, a pattern for the code line, how many of them, and why. One that no longer matches is an error too.
$allowed = @(
    @{ f = 'shared/Testing/Rolls.cs';               s = 'seed = \(ulong\)Random\.Shared\.NextInt64\(1, long\.MaxValue\);'; n = 1; why = 'the one place that draws the run''s seed, where the command line gives none' },
    @{ f = 'prototypes/slice/tests/MusicTest.cs';   s = 'galhack-volumes-\{Guid\.NewGuid\(\):N\}\.cfg'; n = 1; why = 'a temp file''s name, so two runs at once don''t share it: no check reads it' }
)

$clock = '(?:DateTime(?:Offset)?\.(?:Utc)?Now|\bTickCount(?:64)?\b|\bGetTimestamp\s*\(|\bTime\.Get\w+\s*\(|\bElapsed\w*|\bHashCode\.)'
$rules = @(
    @{ n = 'unseeded';    re = '\bnew\s+(?:System\.)?Random\s*\(\s*\)|\bRandom\.Shared\b|\bRandom\??\s+\w+\s*=\s*new\s*\(\s*\)' },
    @{ n = 'engine-dice'; re = '\bGD\.Rand\w*|\bnew\s+(?:Godot\.)?RandomNumberGenerator\b(?!\s*(?:\(\s*\))?\s*\{[^}]*\bSeed\s*=)|\bRandomNumberGenerator\s+\w+\s*=\s*new\s*\(\s*\)(?!\s*\{[^}]*\bSeed\s*=)|\.Randomize\s*\(' },
    @{ n = 'system-dice'; re = '\bGuid\.NewGuid\b|\bGetRandomFileName\b|\bRandomNumberGenerator\.(?:Get|Fill|Create)\w*' },
    @{ n = 'clock-seed';  re = "\b(?:Random|Rng|Hash\.\w+)\s*\([^;]*$clock|\b(?:Random|Rng)\??\s+\w+\s*=\s*new\s*\([^;]*$clock|\b\w*[Ss]eeds?\s*=(?![=>])[^;]*$clock" },
    @{ n = 'game-dice';   re = '\bWorldChoice\.FreshSeed\b|\bWorldChoice\.Fresh\s*\((?:[^(),]|\([^()]*\))*\)' }
) | ForEach-Object { $_.rx = New-Object Text.RegularExpressions.Regex($_.re); $_ }
$any = New-Object Text.RegularExpressions.Regex('Random|\bGD\.Rand|NewGuid|DateTime|TickCount|GetTimestamp|Time\.Get|Elapsed|HashCode\.|WorldChoice\.Fresh')
$held = New-Object Text.RegularExpressions.Regex('\bRandom\??\s+(\w+)\s*[;,)]')

$files = @(Get-ChildItem -Path (Join-Path $root "prototypes\*\tests"), (Join-Path $root "shared\Testing") -Filter *.cs -Recurse |
    Where-Object { $_.FullName -notmatch '[\\/](?:bin|obj)[\\/]' })
if ($files.Count -lt 100) { Write-Host "FAIL  test dice: only $($files.Count) test files found under $root"; exit 1 }
$bad = @(); foreach ($a in $allowed) { $a.seen = 0 }
foreach ($f in $files) {
    $text = [IO.File]::ReadAllText($f.FullName)
    if (-not $any.IsMatch($text)) { continue }
    $rel = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
    # A Random declared bare in this file and filled later: name = new() rolls as new Random() does.
    $names = @($held.Matches($text) | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    $later = if ($names) { New-Object Text.RegularExpressions.Regex("(?<![\w.])(?:$($names -join '|'))\s*(?:\?\?)?=\s*new\s*\(\s*\)") }
    $lines = $text -split "`r?`n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $code = $lines[$i] -replace '^\s*//.*$|\s//\s.*$', ''
        if (-not $code) { continue }
        $hit = $null
        foreach ($r in $rules) { if ($r.rx.IsMatch($code)) { $hit = $r.n; break } }
        if (-not $hit -and $later -and $later.IsMatch($code)) { $hit = 'unseeded' }
        if (-not $hit) { continue }
        $a = $allowed | Where-Object { $_.f -eq $rel -and $code -match $_.s } | Select-Object -First 1
        if ($a -and $a.seen -lt $a.n) { $a.seen++ } else { $bad += "{0}:{1}  {2}  {3}" -f $rel, ($i + 1), $hit, $lines[$i].Trim() }
    }
}
foreach ($b in $bad) { Write-Host "  OWN DICE  $b" }
$stale = @($allowed | Where-Object { $_.seen -ne $_.n })
foreach ($a in $stale) { Write-Host "  STALE     $($a.f) no longer holds '$($a.s)' $($a.n) time(s): take the exception off" }
if ($bad -or $stale) { Write-Host "FAIL  test dice: $($bad.Count) roll(s) in the tests that don't come from the run's seed (Rolls.Of, shared\Testing\Rolls.cs), $($stale.Count) exception(s) out of date"; exit 1 }
Write-Host "PASS  test dice: every roll in $($files.Count) test files comes from the run's seed, but for $($allowed.Count) listed exceptions"
exit 0
