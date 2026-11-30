#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
sample=samples/Maui.Carbon.Daylight
rid=maccatalyst-$(uname -m)
[[ $rid == maccatalyst-x86_64 ]] && rid=maccatalyst-x64
dotnet build "$sample" -c Release -f net11.0-maccatalyst -r "$rid" \
  -p:CarbonAppTargetFrameworks=net11.0-maccatalyst -p:CarbonLibraryTargetFrameworks=net11.0-maccatalyst
export DAYLIGHT_EXERCISE_DIR="${DAYLIGHT_EXERCISE_DIR:-$PWD/out/daylight-exercise/$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$DAYLIGHT_EXERCISE_DIR"
exec "$sample/bin/Release/net11.0-maccatalyst/$rid/Maui.Carbon.Daylight.app/Contents/MacOS/Maui.Carbon.Daylight"
