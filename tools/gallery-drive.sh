#!/usr/bin/env bash
# Drives a running gallery from the shell: open pages, tap, hover, focus, press keys, type and scroll, then save
# screenshots or dump the visual tree (samples/Maui.Carbon.Gallery/Infrastructure/DriveRunner.cs does the work).
#
#   tools/gallery-drive.sh start [--build] [--config Release|Debug]   launch the gallery in drive mode
#   tools/gallery-drive.sh 'open forms-dropdown' 'tap @CdsDropdown' 'shot open'   run commands in order, print results
#   tools/gallery-drive.sh < commands.txt                             the same, one command per line
#   tools/gallery-drive.sh help                                       list the commands
#   tools/gallery-drive.sh stop
#
# The gallery stays open between calls, so a page keeps its state (an open menu, a typed value). Screenshots go to
# out/drive/shots (CARBON_DRIVE_DIR moves the whole directory). A call exits 1 when a command fails; the commands after
# it are skipped. Must run outside any sandbox with window-server access.
set -uo pipefail
cd "$(dirname "$0")/.."
# tools/relay-drive.sh sets CARBON_DRIVE_APP=relay: the same commands, against Relay (its own directory, out/relay-drive).
APP="${CARBON_DRIVE_APP:-gallery}"
case "$APP" in
  gallery) NAME=Maui.Carbon.Gallery; LABEL=gallery; DEFAULT_DIR="$PWD/out/drive"
    CATALYST_ONLY=(-p:TargetFrameworks=net11.0-maccatalyst) ;;
  # Relay.Core targets plain net11.0, so narrow the app and the library rather than every project's TargetFrameworks.
  relay) NAME=Maui.Carbon.Relay; LABEL=Relay; DEFAULT_DIR="$PWD/out/relay-drive"
    CATALYST_ONLY=(-p:CarbonAppTargetFrameworks=net11.0-maccatalyst -p:CarbonLibraryTargetFrameworks=net11.0-maccatalyst) ;;
  *) echo "CARBON_DRIVE_APP must be gallery or relay" >&2; exit 2 ;;
esac
DIR="${CARBON_DRIVE_DIR:-$DEFAULT_DIR}"
TIMEOUT="${CARBON_DRIVE_TIMEOUT:-60}"

running() { [[ -f "$DIR/ready" ]] && kill -0 "$(cat "$DIR/ready")" 2>/dev/null; }

send() {
  running || { echo "the $LABEL is not running in drive mode ($0 start)" >&2; return 1; }
  mkdir -p "$DIR/in" "$DIR/out"
  local id result
  id="$(date +%Y%m%d%H%M%S)-$$-$RANDOM"
  printf '%s\n' "$@" > "$DIR/in/$id.tmp" && mv "$DIR/in/$id.tmp" "$DIR/in/$id.cmd"
  result="$DIR/out/$id.txt"
  local end=$((SECONDS + TIMEOUT))
  while [[ ! -f "$result" ]]; do
    if ! running && [[ ! -f "$result" ]]; then echo "the $LABEL quit" >&2; return 1; fi
    (( SECONDS < end )) || { echo "no answer in ${TIMEOUT}s (CARBON_DRIVE_TIMEOUT)" >&2; return 1; }
    sleep 0.1
  done
  cat "$result"
  if grep -q '^error: ' "$result"; then rm -f "$result"; return 1; fi
  rm -f "$result"
}

stop() {
  running || { rm -f "$DIR/ready"; return 0; }
  local pid; pid="$(cat "$DIR/ready")"
  send quit >/dev/null 2>&1
  for _ in $(seq 1 50); do kill -0 "$pid" 2>/dev/null || return 0; sleep 0.2; done
  kill "$pid" 2>/dev/null; rm -f "$DIR/ready"
}

start() {
  local config=Release build=0
  while [[ $# -gt 0 ]]; do
    case "$1" in
      --build) build=1; shift ;;
      --config) config="$2"; shift 2 ;;
      *) echo "unknown option $1" >&2; return 2 ;;
    esac
  done
  local app="samples/$NAME/bin/$config/net11.0-maccatalyst/maccatalyst-arm64/$NAME.app"
  stop
  if [[ $build == 1 ]]; then
    # Mac Catalyst only, so the build also works where the iOS workload is not installed.
    dotnet build "samples/$NAME" -c "$config" -f net11.0-maccatalyst -r maccatalyst-arm64 "${CATALYST_ONLY[@]}" \
      -v:minimal -clp:NoSummary || return 1
  fi
  [[ -d "$app" ]] || { echo "no app at $app (add --build)" >&2; return 1; }
  rm -rf "$DIR"; mkdir -p "$DIR"
  open -n --env CARBON_DRIVE_DIR="$DIR" "$app"
  for _ in $(seq 1 300); do
    if running; then echo "$LABEL running in drive mode (pid $(cat "$DIR/ready")), screenshots in $DIR/shots"; return 0; fi
    sleep 0.1
  done
  echo "the $LABEL did not start drive mode in 30s" >&2; return 1
}

case "${1:-}" in
  start) shift; start "$@" ;;
  stop) stop ;;
  "")
    if [[ -t 0 ]]; then sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'; exit 2; fi
    lines=()
    while IFS= read -r line || [[ -n "$line" ]]; do lines+=("$line"); done
    [[ ${#lines[@]} -gt 0 ]] || exit 0
    send "${lines[@]}" ;;
  *) send "$@" ;;
esac
