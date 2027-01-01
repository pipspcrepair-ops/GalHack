# Points .NET, NuGet and Godot at the project's local .tools folder so nothing lands on C:.
# Dot-source it:  . .\tools\env.ps1

$root = Split-Path -Parent $PSScriptRoot
$tools = Join-Path $root ".tools"

$env:DOTNET_ROOT = Join-Path $tools "dotnet"
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_HOME = Join-Path $tools "dotnet-home"
$env:NUGET_PACKAGES = Join-Path $tools "nuget\packages"
$env:NUGET_HTTP_CACHE_PATH = Join-Path $tools "nuget\http-cache"
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $tools "nuget\plugins-cache"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
# A method with a loop is compiled once, in full, before it first runs, and not a second time in the middle of a tick (T4.10, prototypes/slice/src/Game/CompiledOnce.cs).
# Godot's own program reads no project's settings for this, so whatever plays or tests from source has it from here. (Set before, it stays: a comparison sets 1.)
if (-not $env:DOTNET_TC_QuickJitForLoops) { $env:DOTNET_TC_QuickJitForLoops = "0" }
$env:TEMP = Join-Path $tools "tmp"
$env:TMP = $env:TEMP
New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null
# Godot keeps each project's user:// data (shader cache, logs, test saves) under
# %APPDATA%\Godot\app_userdata. Point it at this checkout's own .tools-local folder: on G:, off C:,
# and never shared between worktrees, so two checkouts testing the same prototype at once can't
# overwrite each other's saves (.tools itself is a junction shared by every worktree).
$env:APPDATA = Join-Path $root ".tools-local\appdata"
New-Item -ItemType Directory -Force -Path $env:APPDATA | Out-Null

$GodotDir = Join-Path $tools "godot\Godot_v4.7.2-stable_mono_win64"
$GodotEditor = Join-Path $GodotDir "Godot_v4.7.2-stable_mono_win64.exe"
$GodotConsole = Join-Path $GodotDir "Godot_v4.7.2-stable_mono_win64_console.exe"

# The test queue's state (the "pause", "lead pause", "one" and "quiet-last" files) lives in ONE machine-wide folder, because the
# 4-Godot-run limit is machine-wide: every worktree's .tools is a junction to the same place. Only the scripts live in the repo.
$queueState = Join-Path $tools "queue"
New-Item -ItemType Directory -Force -Path $queueState | Out-Null

# The kinds a run's world is one of (T1.15), in one fixed order, as WorldChoice.Kinds lists them: the world-layer types whose "arch"
# names a variant the planet generator makes (poi-generator/data/world-layers.txt against planet-generator/src/Gen/Archetypes.cs), then
# barren, an airless body's kind: one kind, as its layer type follows what the body is made of (its barren.* arches are left out), then search, a start whose world the start's search picks (F66). A kind joins when its layer gains terrain; nothing else changes the list.
function Get-Kinds {
    $made = @(Select-String -Path (Join-Path $root "prototypes\planet-generator\src\Gen\Archetypes.cs") -Pattern 'Archetype = Archetype\.(\w+), Variant = \d+, VariantName = "([^"]+)"' |
        ForEach-Object { "$($_.Matches[0].Groups[1].Value.ToLower()).$($_.Matches[0].Groups[2].Value -replace ' ', '_')" })
    @(Get-Content (Join-Path $root "prototypes\poi-generator\data\world-layers.txt") | ForEach-Object { if ($_ -match '^type (\w+) \|.*\| arch ([\w.]+) \|' -and $made -contains $Matches[2] -and $Matches[2] -notlike 'barren.*') { $Matches[1] } }) + "barren" + "search"
}

# The kinds' one counter (T1.15): this worktree's position in the list (.tools-local\kind), stepped under a lock so runs started together
# each take their own. A run the queue gives a world takes one step (godot-q.ps1), so no kind repeats until all have run. A batch
# (test-all.ps1) takes one step as it starts, a fresh cycle, and gives its runs the list in order from there: the next batch starts a kind
# later, so every scene meets a new kind each batch (a batch started at the list's head would give each scene the same kind every time).
function Step-Kinds {
    $lock = New-Object System.Threading.Mutex($false, "Global\GalHackKind_$((Split-Path -Leaf $root) -replace '[^A-Za-z0-9_-]', '_')")
    try { [void]$lock.WaitOne() } catch [System.Threading.AbandonedMutexException] { }
    try {
        $file = Join-Path $root ".tools-local\kind"
        $at = 0; if (Test-Path $file) { [void][int]::TryParse((Get-Content $file -Raw), [ref]$at) }
        [IO.File]::WriteAllText($file, "$($at + 1)")
    } finally { $lock.ReleaseMutex(); $lock.Dispose() }
    $at
}

# A fresh seed for a run's world: one of about 9 quintillion, positive as a long (WorldChoice.FreshSeed's range).
function New-Seed { $b = New-Object byte[] 8; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Math]::Max(1L, [BitConverter]::ToInt64($b, 0) -band [long]::MaxValue) }

# Logs are UTF-8 (PowerShell's `*>` and `>` write UTF-16): run a command through this to echo it and append it to a log file.
#   & $queue ... 2>&1 | Tee-Utf8 $log
function Tee-Utf8([Parameter(Mandatory, Position = 0)][string]$Path, [Parameter(ValueFromPipeline)]$InputObject) {
    begin { $w = New-Object IO.StreamWriter($Path, $true, (New-Object Text.UTF8Encoding($false))); $w.AutoFlush = $true }
    process { $line = "$InputObject"; $w.WriteLine($line); $line }
    end { $w.Dispose() }
}
