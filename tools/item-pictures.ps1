# Brings the pictures in the item lists (prototypes/slice/data/pictures) up to date with the models: builds the slice and draws, in a
# window through the queue, those missing or whose object looks different now; takes out those of nothing. Commit what it changes.
#   .\tools\item-pictures.ps1
# -All: draw every one again.

param([switch]$All)

. "$PSScriptRoot\env.ps1"
$slice = Join-Path $root "prototypes\slice"
dotnet build (Join-Path $slice "Slice.csproj") -nologo -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$extra = @(); if ($All) { $extra = @("--all") }
& (Join-Path $PSScriptRoot "godot-q.ps1") -Console -After $extra --resolution 320x180 --path $slice res://tools/ItemPictures.tscn
exit $LASTEXITCODE
