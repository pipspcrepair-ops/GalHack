# Builds every prototype and runs all of its headless test scenes. Exits non-zero if any fail.
# A headless test scene is any prototypes/<name>/tests/*Test.tscn or *Probe.tscn. Sidecar files beside a scene:
#   *.args    extra Godot arguments for that scene only (e.g. "--fixed-fps 60")
#   *.manual  skips the scene (its first line says why)
#   *.passes  one extra pass per line, each with that line as the test's own arguments (after "--"), e.g. ClimateTest's
#             "--airless" (the plain pass always runs)
#   *.quiet   timing checks that fail under machine load: the scene runs only in a quiet window (quiet.ps1), at the end
# Every Godot run goes through the machine-wide queue (godot-q.ps1: at most 4 at once, owner 22 Nov), so a full run never adds a
# fifth, and waits while a pause is up. The full output is also written to -Log, as UTF-8.
# Each run's end is logged as "RESULT <label> exit <code>" (gate.ps1 reads the log). -Only: just those scene names, for proof and
# confirmation runs (a merge gate runs them all). A scene past $env:GODOT_Q_TIMEOUT (godot-q.ps1) fails with exit 124.
#   .\tools\test-all.ps1 [-Log path] [-Only SceneName,...]
param([string]$Log = "", [string[]]$Only = @())

. "$PSScriptRoot\env.ps1"
. "$PSScriptRoot\quiet.ps1"
$queue = Join-Path $PSScriptRoot "godot-q.ps1"
if (-not $Log) { $Log = Join-Path $env:TEMP ("test-all-" + (Get-Date -Format "yyyyMMdd-HHmmss") + ".log") }
Write-Host "Log: $Log"
$quietScenes = @()
$failed = @()
$ran = 0

# One scene: its plain pass, then each pass its .passes file lists. -Lead inside a quiet window.
function Invoke-Scene($proto, $scene, $res, $extra, [switch]$Lead) {
    $passesFile = [IO.Path]::ChangeExtension($scene.FullName, ".passes")
    $passes = @("")
    if (Test-Path $passesFile) { $passes += @(Get-Content $passesFile | Where-Object { $_.Trim() }) }
    foreach ($pass in $passes) {
        $user = @($pass -split '\s+' | Where-Object { $_ })
        $label = "$($proto.Name) $res" + $(if ($user) { " -- $($user -join ' ')" } else { "" })
        "=== $label ===" | Add-Content -Path $Log -Encoding UTF8
        $out = @(& $queue -Console -Headless -Lead:$Lead -After $user @extra --path $proto.FullName $res 2>&1 | Tee-Utf8 $Log)
        $code = $LASTEXITCODE
        $script:ran++
        "RESULT $label exit $code" | Add-Content -Path $Log -Encoding UTF8
        $summary = ($out | Select-String -Pattern 'ALL PASSED|FAIL' | Select-Object -Last 1)
        # Random-world tests print "world: seed N, type"; show them so a run can be replayed with --seed.
        $worlds = ($out | Select-String -Pattern '^world: ' | ForEach-Object { $_.Line -replace '^world: ', '' } | Select-Object -Unique) -join '; '
        if ($code) {
            Write-Host "FAIL  $label (exit $code)"
            $out | Select-String -Pattern 'FAIL' | Select-Object -First 10 | ForEach-Object { Write-Host "      $_" }
            if ($worlds) { Write-Host "      on: $worlds" }
            $script:failed += $label
        } else {
            Write-Host "PASS  $label  $summary"
            if ($worlds) { Write-Host "      on: $worlds" }
        }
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

foreach ($proto in Get-ChildItem -Path (Join-Path $root "prototypes") -Directory) {
    $scenes = Get-ChildItem -Path (Join-Path $proto.FullName "tests") -Include *Test.tscn, *Probe.tscn -File -Recurse -ErrorAction SilentlyContinue
    if (-not $scenes) { continue }

    $csproj = Get-ChildItem -Path $proto.FullName -Filter *.csproj | Select-Object -First 1
    dotnet build $csproj.FullName -nologo -v q | Out-Null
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
        $argsFile = [IO.Path]::ChangeExtension($scene.FullName, ".args")
        $extra = @()
        if (Test-Path $argsFile) { $extra = (Get-Content $argsFile -Raw).Trim() -split '\s+' }
        if (Test-Path ([IO.Path]::ChangeExtension($scene.FullName, ".quiet"))) { $quietScenes += [pscustomobject]@{ Proto = $proto; Scene = $scene; Res = $res; Extra = $extra }; continue }
        Invoke-Scene $proto $scene $res $extra
    }
}

if ($quietScenes) {
    Enter-Quiet -Tag "test-all"
    try { foreach ($q in $quietScenes) { Invoke-Scene $q.Proto $q.Scene $q.Res $q.Extra -Lead } }
    finally { Exit-Quiet }
}

"DONE $ran" | Add-Content -Path $Log -Encoding UTF8
if ($failed) {
    Write-Host "`n$($failed.Count) of $ran test scenes failed:"
    $failed | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "`nAll $ran test scenes passed."
exit 0
