# F66's finish line: no code outside the tests asks whether a world or system is the start (owner, 9 Dec: "A starter worlds is ONLY a
# world we start from"). Scans prototypes\*\src and shared (comments and tests left out) for the names that carry the start's identity
# and fails on any read not on the allow-list below, naming file and line. No Godot; a second or two.
#   .\tools\start-identity.ps1 [-List]     -List prints every read with its class instead of judging
param([switch]$List)
. "$PSScriptRoot\env.ps1"

# What carries it: the start's record, the game's place, the share's start body, the home system and its first world, each by name.
$carries = '\bStartPlace\b|\bStartOn\b|\bGame\.Place\b|\bPlace\??\.(?:Body|Star|System|Galaxy|Set|Share|Context)\b|\b(?:Share|share)\??\.(?:Start|Ground)\b|\bHomeStar\b|\bHomeSystem\b|\bHomeParked\b|\bParkHome\b|\bFirstOrbit\b|\bHome\.First\b|\b[Ww]orlds\.Home\b|\b_start\??\.(?:Star|Set|Share)\b'
# A bare "Home" (the start system in play) in the world manager's own files.
$bareHome = '(?<![.\w])Home(?![\w(])'

# Allowed: file (by name) and the symbol it reads. The bunker's placing; the search's rim depth default; the search's environment
# checks (breathing and the provisional gravity).
$allowed = @(
    @{ f = 'StartPlace.cs';     t = '*';          why = 'the search itself: its rim depth default and its environment checks (StartOn); the bunker its set carries' },
    @{ f = 'Requirements.cs';   t = '*';          why = 'the start set: the rim depth default and the bunker want' },
    @{ f = 'BuildContext.cs';   t = '*';          why = 'the share: the bunker want stands on the body the start took (Ground)' },
    @{ f = 'StarProfile.cs';    t = '*';          why = 'carries the start set (the bunker want) at the start star' },
    @{ f = 'WorldChoice.cs';    t = '*';          why = 'the start screen and tests choose what the search is asked (depth, kind) and read what it found' },
    @{ f = 'Game.cs';           t = '*'; why = 'the game makes its start and sets the bunker down' },
    @{ f = 'Main.cs';           t = '*';          why = 'the tool''s start, the same search' },
    @{ f = 'SurfaceZone.cs';    t = '*';          why = 'a test''s start through the same search' }
)
# Known strays: reads that change what the game does if deleted, so they are the owner's to rule. Each is named, counted and printed
# on every run; the list only shrinks.
$pending = @(
    @{ f = 'Spaceflight.Fold.cs'; t = '*'; why = 'the start system parks when left and is never freed (T3.4)' },
    @{ f = 'WorldManager*.cs'; t = '*'; why = 'the world manager: the start system is first in play, parked, never freed (T3.4), and keeps the plain record names' },
    @{ f = 'Spaceflight.cs'; t = 'FirstOrbit'; why = 'only the start orbit''s wrecks are charted' },
    @{ f = 'MapLevels.cs'; t = 'HomeStar'; why = 'YOUR WORLD is marked only at the start star' },
    @{ f = 'EscapeMenu.cs'; t = 'Place'; why = 'the menu names the start''s world type' }
)

$files = @(Get-ChildItem -Path (Join-Path $root "prototypes\*\src"), (Join-Path $root "shared") -Filter *.cs -Recurse |
    Where-Object { $_.FullName -notmatch '[\/](tests|Testing)[\/]' })
$bad = @(); $ok = 0; $wait = @(); $reads = 0
foreach ($f in $files) {
    $lines = [IO.File]::ReadAllLines($f.FullName); $worldMgr = $f.Name -like 'WorldManager*.cs'
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $code = $lines[$i] -replace '//.*$', ''
        $m = [regex]::Matches($code, $carries); if ($worldMgr) { $m = @($m) + @([regex]::Matches($code, $bareHome)) }
        foreach ($x in $m) {
            $reads++; $tok = $x.Value
            $a = $allowed | Where-Object { $f.Name -like $_.f -and ($_.t -eq '*' -or $tok -eq $_.t) } | Select-Object -First 1
            $p = $pending | Where-Object { $f.Name -like $_.f -and ($_.t -eq '*' -or $tok -match [regex]::Escape($_.t)) } | Select-Object -First 1
            $rel = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
            if ($a) { $ok++; if ($List) { "allowed  {0}:{1}  {2}" -f $rel, ($i + 1), $tok } }
            elseif ($p) { $wait += "{0}  {1}" -f $rel, $p.why; if ($List) { "PENDING  {0}:{1}  {2}" -f $rel, ($i + 1), $tok } }
            else { $bad += "{0}:{1}  {2}   {3}" -f $rel, ($i + 1), $tok, $lines[$i].Trim() }
        }
    }
}
if ($List) { "{0} reads: {1} allowed, {2} pending, {3} stray" -f $reads, $ok, $wait.Count, $bad.Count }
foreach ($b in $bad) { Write-Host "  START READ  $b" }
foreach ($w in ($wait | Sort-Object -Unique)) { Write-Host "  pending     $w" }
if ($bad) { Write-Host "FAIL  start identity: $($bad.Count) read(s) of whether a world or system is the start, outside the bunker's placing and the search's rim depth and environment checks"; exit 1 }
Write-Host "PASS  start identity: $ok allowed read(s), $($wait.Count) pending the owner's ruling (listed above)"
