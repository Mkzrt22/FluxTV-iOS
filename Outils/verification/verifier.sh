#!/bin/bash
# Contrôle de compilation complet de FluxTV Xbox hors de Windows : XAML bien formé, {StaticResource} existants,
# puis compilation de tout le C# (Core, Services, UI, Views, App) avec les champs générés depuis les .xaml.
# Prérequis : .NET 8 (Ubuntu : apt-get install -y dotnet-sdk-8.0), python3, curl. Affiche les erreurs seulement.
set -u
ICI="$(cd "$(dirname "$0")" && pwd)"
RACINE="$(cd "$ICI/../.." && pwd)"
mkdir -p "$ICI/.cache"
# Win2D (animation de lancement) : seulement ses métadonnées, téléchargées une fois depuis nuget.org
if [ ! -f "$ICI/.cache/win2d/lib/uap10.0/Microsoft.Graphics.Canvas.winmd" ]; then
  curl -sSfL -o "$ICI/.cache/win2d.nupkg" https://api.nuget.org/v3-flatcontainer/win2d.uwp/1.26.0/win2d.uwp.1.26.0.nupkg || { echo "Téléchargement de Win2D impossible"; exit 1; }
  mkdir -p "$ICI/.cache/win2d" && (cd "$ICI/.cache/win2d" && unzip -q -o ../win2d.nupkg 'lib/uap10.0/*')
fi
# FFmpegInteropX (films et épisodes lus par FFmpeg) : seulement ses métadonnées, même version que le projet
if [ ! -f "$ICI/.cache/ffmpeg/lib/uap10/FFmpegInteropX.winmd" ]; then
  curl -sSfL -o "$ICI/.cache/ffmpeg.nupkg" https://api.nuget.org/v3-flatcontainer/ffmpeginteropx.uwp.lib/2.1.0/ffmpeginteropx.uwp.lib.2.1.0.nupkg || { echo "Téléchargement de FFmpegInteropX impossible"; exit 1; }
  mkdir -p "$ICI/.cache/ffmpeg" && (cd "$ICI/.cache/ffmpeg" && unzip -q -o ../ffmpeg.nupkg 'lib/uap10/*')
fi
python3 "$ICI/gen.py" "$RACINE" "$ICI/.cache/Xaml.g.cs" >/dev/null || exit 1
python3 "$ICI/ressources.py" "$RACINE"
cd "$ICI" && DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 dotnet build verification.csproj -nologo -v q -clp:NoSummary 2>&1 \
  | grep -E " error |error CS|: error" | sed -E "s#$RACINE/##; s# \[[^]]*\]##" | sort -u
echo "Contrôle terminé (aucune ligne « error » ci-dessus = tout compile)."
