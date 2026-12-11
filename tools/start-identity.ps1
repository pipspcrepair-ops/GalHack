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

# Allowed: file and the symbol it reads (a pattern for the code line that declares or uses it; no whole-file allows). The bunker's
# placing; the search's rim depth default; the search's environment checks (breathing and the provisional gravity).
$allowed = @(
    @{ f = 'StartPlace.cs';   s = 'record StartPlace|StartPlace (?:Of|In)\(|new StartPlace\(|Orbiter StartOn\(|StartOn\(system'; why = 'the search itself: its rim depth default and its environment checks (StartOn); the bunker its set carries' },
    @{ f = 'BuildContext.cs'; s = 'Requirements Set =>';  why = 'the share: the bunker want stands on the body the start took (Share.Ground)' },
    @{ f = 'StarProfile.cs';  s = 'StartPlace _start|StarProfile\(StartPlace|Carried\(int|Share\(int'; why = 'carries the start set (the bunker want) at the start star' },
    @{ f = 'WorldChoice.cs';  s = 'MoonsOf\(StartPlace|MoonOf\(StartPlace|Having\(string|StartPlace Place\(\)|KeyOf\(StartAt'; why = 'the start screen and tests choose what the search is asked (depth, kind) and read what it found' },
    @{ f = 'Game.cs';         s = 'StartPlace Place \{|Task<.*StartPlace> (?:_finding|found)|start: star|Zone = new SurfaceZone'; why = 'the game makes its start and sets the bunker down' },
    @{ f = 'Main.cs';         s = 'StartPlace place = StartPlace\.Of'; why = 'the tool''s start, the same search' },
    @{ f = 'SurfaceZone.cs';  s = 'StartPlace place = ';  why = 'a test''s start through the same search' },
    @{ f = 'WorldManager.Points.cs'; s = 'Home\.First'; why = 'the sleeper''s start point (the bunker''s site): Home.First holds the first world''s ground till play' }
)
# T3.4 deletes these (its text: "Deletes: ParkHome. The start system is frozen, kept about 2 minutes and freed like any star's"; it waits
# on T3.2's records): the home system parked and never freed, by file and symbol. Nothing else goes on this list; the list only shrinks.
$pending = @(
    @{ f = 'Spaceflight.Fold.cs';      s = 'worlds\.Home|ParkHome|HomeParked'; why = 'ParkHome, HomeParked and the home system test (worlds.Home) in a fold''s Left' },
    @{ f = 'WorldManager.Systems.cs';  s = 'SystemInPlay Home =>|HomeStar =>|HomeSystem =>|HomeParked \{|Profile =>'; why = 'Home, HomeStar, HomeSystem, HomeParked, Profile: the first system in play, never freed' },
    @{ f = 'WorldManager.cs';          s = '_systems\.Add\(new SystemInPlay|FirstOrbit =>|Orbits => Home|\?\? Home'; why = 'AddStart, FirstOrbit, Orbits and the Home fallback of a zone outside any system' },
    @{ f = 'WorldManager.Ledger.cs';   s = 'SystemOf\(zone\) != Home'; why = 'freed = SystemOf(zone) != Home: only a freed system records where things stood' },
    @{ f = 'WorldManager.Making.cs';   s = '\(Home\.Light|Home\.Orbits\.Add|BodyZone\(moon, Home'; why = 'PlanetBuilt, MakeStartOrbit and MakeMoons put the first system''s sky, orbit and moons on Home' }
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
            $a = $allowed | Where-Object { $f.Name -like $_.f -and ($code -match $_.s) } | Select-Object -First 1
            $p = $pending | Where-Object { $f.Name -like $_.f -and ($code -match $_.s) } | Select-Object -First 1
            $rel = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
            if ($a) { $ok++; if ($List) { "allowed  {0}:{1}  {2}" -f $rel, ($i + 1), $tok } }
            elseif ($p) { $wait += "{0}  {1}" -f $rel, $p.why; if ($List) { "PENDING  {0}:{1}  {2}" -f $rel, ($i + 1), $tok } }
            else { $bad += "{0}:{1}  {2}   {3}" -f $rel, ($i + 1), $tok, $lines[$i].Trim() }
        }
    }
}
if ($List) { "{0} reads: {1} allowed, {2} pending, {3} stray" -f $reads, $ok, $wait.Count, $bad.Count }
foreach ($b in $bad) { Write-Host "  START READ  $b" }
if ($wait) { Write-Host "T3.4 deletes these:" }
foreach ($w in ($wait | Sort-Object -Unique)) { Write-Host "  $w" }
if ($bad) { Write-Host "FAIL  start identity: $($bad.Count) read(s) of whether a world or system is the start, outside the bunker's placing and the search's rim depth and environment checks"; exit 1 }
Write-Host "PASS  start identity: $ok allowed read(s), $($wait.Count) T3.4 deletes (listed above)"
