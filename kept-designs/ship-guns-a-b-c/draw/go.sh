# builds the engine-free drawing tool and runs it: models named, or "nopics", "outline"
cd "/f/Galhack test/ship-guns/draw"; while [ -e /g/GalHack/.tools/queue/pause ]; do sleep 5; done
export NUGET_PACKAGES=G:/GalHack/.tools/nuget/packages DOTNET_CLI_HOME=G:/GalHack/.tools/dotnet-home TEMP=G:/GalHack/.tools/tmp TMP=G:/GalHack/.tools/tmp DOTNET_ROOT=G:/GalHack/.tools/dotnet
/g/GalHack/.tools/dotnet/dotnet.exe build Draw.csproj -c Release -v q --nologo 2>&1 | grep -E "error" | sort -u | cut -c1-230 | head -${ERR:-12}; [ -n "$(find ../mini -name "*.cs" -newer bin/Release/net10.0/Draw.dll)" ] && { echo NOT BUILT; exit 1; }
[ "$1" = build ] && exit
/g/GalHack/.tools/dotnet/dotnet.exe bin/Release/net10.0/Draw.dll "$@" 2>&1 | cut -c1-900
