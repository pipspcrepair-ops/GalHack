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

# Logs are UTF-8 (PowerShell's `*>` and `>` write UTF-16): run a command through this to echo it and append it to a log file.
#   & $queue ... 2>&1 | Tee-Utf8 $log
function Tee-Utf8([Parameter(Mandatory, Position = 0)][string]$Path, [Parameter(ValueFromPipeline)]$InputObject) {
    begin { $w = New-Object IO.StreamWriter($Path, $true, (New-Object Text.UTF8Encoding($false))); $w.AutoFlush = $true }
    process { $line = "$InputObject"; $w.WriteLine($line); $line }
    end { $w.Dispose() }
}
