# builds the small project and draws the looks named (all, with none named); waits for the pause and the build lock's owner like every build
cd "/f/Galhack test/sleeper-tool/mini"; Q=/g/GalHack/.tools/queue/pause; while [ -e $Q ]; do sleep 5; done
/g/GalHack/.tools/dotnet/dotnet.exe build Mini.csproj -c Debug -v q --nologo 2>&1 | grep -E "error|rror\(s\)" | sort -u | cut -c1-230 | head -12
A=""; for a in "$@"; do A="$A,'$a'"; done; A="${A#,}"
powershell -NoProfile -ExecutionPolicy Bypass -Command "& 'G:\GalHack-wt\cone\tools\godot-q.ps1' -Console -After @($A) --resolution 320x180 --path 'F:\Galhack test\sleeper-tool\mini' res://main.tscn" 2>&1 | tr -d '\0' | grep -vE "^queue|^$|Godot Engine|Vulkan|OpenGL" | cut -c1-260  | head -${LINES_MAX:-90}
python sheet.py
