# Builds one project for a test, a gate or a measurement. Dot-source it:  . .\tools\build.ps1 ; Build-Project <csproj> [-Quiet]
#   $LASTEXITCODE is dotnet's.
# The compiler skips a project whose sources are all older than its last output. A file put back with an older date (Copy-Item, a move, a
# restore from a kept copy) looks built, and the run plays the code that was there before: a proof's green that tested the red's line
# (23 Dec, the thin windows). So each build keeps the date of every source it saw, beside its output, and a source whose date has changed
# since and is still older than the output is dated now, and named, before the next one.
. "$PSScriptRoot\env.ps1"

function Get-SourceDates {
    $at = @{}
    foreach ($f in & git -C $root -c core.quotepath=off ls-files -co --exclude-standard -- '*.cs' '*.csproj') {
        $i = [IO.FileInfo](Join-Path $root $f)
        if ($i.Exists) { $at[$f] = $i.LastWriteTimeUtc.Ticks }
    }
    $at
}

function Build-Project([Parameter(Mandatory)][string]$Csproj, [switch]$Quiet) {
    $temp = Join-Path (Split-Path $Csproj) ".godot\mono\temp"
    $kept = Join-Path $temp "built-from.txt"
    $dates = Get-SourceDates
    if (Test-Path $kept) {
        $built = (Get-Item $kept).LastWriteTimeUtc.Ticks
        $back = @(foreach ($line in [IO.File]::ReadAllLines($kept)) {
            $was, $f = $line -split "`t", 2
            if ($dates.ContainsKey($f) -and $dates[$f] -ne [long]$was -and $dates[$f] -lt $built) { $f }
        })
        if ($back.Count) {
            foreach ($f in $back) { $i = [IO.FileInfo](Join-Path $root $f); $i.LastWriteTime = Get-Date; $dates[$f] = $i.LastWriteTimeUtc.Ticks }
            Write-Host "build: $($back.Count) source(s) changed since the last build but carried an older date, which the compiler would have skipped; dated now: $(($back | Select-Object -First 6) -join ', ')"
        }
    }
    if ($Quiet) { dotnet build $Csproj -nologo -v q | Out-Null } else { dotnet build $Csproj -nologo -v q }
    if ($LASTEXITCODE) { return }
    $new = $dates.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1
    $dll = Get-ChildItem (Join-Path $temp "bin\Debug") -Filter "$([IO.Path]::GetFileNameWithoutExtension($Csproj)).dll" -ErrorAction SilentlyContinue | Select-Object -First 1
    $null = [IO.Directory]::CreateDirectory($temp) # (a project that isn't Godot's builds elsewhere: a fresh tree has no such folder)
    [IO.File]::WriteAllLines($kept, [string[]]@($dates.GetEnumerator() | ForEach-Object { "$($_.Value)`t$($_.Key)" }))
    if ($dll) { Write-Host "build: $($dll.Name) of $($dll.LastWriteTime.ToString('d MMM HH:mm:ss')); the tree's newest source is $($new.Key), $(([datetime]::new($new.Value, 'Utc')).ToLocalTime().ToString('d MMM HH:mm:ss'))" }
}
