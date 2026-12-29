# builds this small project and draws the models named (all, with none named), through the queue
cd "/f/Galhack test/ship-guns/mini"; Q=/g/GalHack/.tools/queue/pause; while [ -e $Q ]; do sleep 5; done
export NUGET_PACKAGES=G:/GalHack/.tools/nuget/packages DOTNET_CLI_HOME=G:/GalHack/.tools/dotnet-home TEMP=G:/GalHack/.tools/tmp TMP=G:/GalHack/.tools/tmp
/g/GalHack/.tools/dotnet/dotnet.exe build Mini.csproj -c Debug -v q --nologo 2>&1 | grep -E "error|rror\(s\)" | sort -u | cut -c1-230 | head -${ERR:-12}
[ "$1" = build ] && exit
A=""; for a in "$@"; do A="$A,'$a'"; done; A="${A#,}"
powershell -NoProfile -ExecutionPolicy Bypass -Command "& 'G:\GalHack-wt\cone\tools\godot-q.ps1' -Console -After @($A) --resolution 320x180 --path 'F:\Galhack test\ship-guns\mini' res://main.tscn" 2>&1 | tr -d '\0' | grep -vE "^queue|^$|Godot Engine|Vulkan|OpenGL" | cut -c1-400 | head -${LINES_MAX:-60}
