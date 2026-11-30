#!/usr/bin/env bash
# Drives a .NET MAUI app running in Maui.Carbon drive mode (package Waring.Maui.Carbon.Drive) from the shell.
#
#   drive.sh start <App.app | executable> [--env NAME=VALUE]... [--front] [-- app arguments]
#                                                 launch the app in drive mode and wait until it reads commands
#   drive.sh 'open settings' 'tap "Save"' 'shot saved'   run commands in order and print the answers
#   drive.sh < commands.txt                          the same, one command per line
#   drive.sh help                                    the commands the app understands
#   drive.sh status | dir | stop                     is it running, where its files are, quit it
#
# CARBON_DRIVE_DIR is the drive directory (default ${TMPDIR:-/tmp}/carbon-drive); screenshots go to its shots/ folder.
# Use a different directory per app to drive two at once. CARBON_DRIVE_TIMEOUT is the seconds to wait for an answer (60).
# A call exits 1 when a command fails ("error: ..."); the commands after it are skipped. The app stays open between
# calls, so state (an open menu, typed text) carries over. A .app opens in the background (--front brings it forward).
set -uo pipefail

DIR="${CARBON_DRIVE_DIR:-${TMPDIR:-/tmp}/carbon-drive}"
DIR="${DIR%/}"
TIMEOUT="${CARBON_DRIVE_TIMEOUT:-60}"

running() { [[ -f "$DIR/ready" ]] && kill -0 "$(cat "$DIR/ready")" 2>/dev/null; }

send() {
  running || { echo "no app is running in drive mode for $DIR ($0 start <app>)" >&2; return 1; }
  mkdir -p "$DIR/in" "$DIR/out"
  local id result end
  id="$(date +%Y%m%d%H%M%S)-$$-$RANDOM"
  # Written under another name and renamed, so the app never reads half a file.
  printf '%s\n' "$@" > "$DIR/in/$id.tmp" && mv "$DIR/in/$id.tmp" "$DIR/in/$id.cmd"
  result="$DIR/out/$id.txt"
  end=$((SECONDS + TIMEOUT))
  while [[ ! -f "$result" ]]; do
    if ! running && [[ ! -f "$result" ]]; then echo "the app quit" >&2; return 1; fi
    (( SECONDS < end )) || { echo "no answer in ${TIMEOUT}s (CARBON_DRIVE_TIMEOUT)" >&2; return 1; }
    sleep 0.1
  done
  cat "$result"
  if grep -q '^error: ' "$result"; then rm -f "$result"; return 1; fi
  rm -f "$result"
}

stop() {
  running || { rm -f "$DIR/ready"; return 0; }
  local pid
  pid="$(cat "$DIR/ready")"
  send quit >/dev/null 2>&1
  for _ in $(seq 1 50); do kill -0 "$pid" 2>/dev/null || { rm -f "$DIR/ready"; return 0; }; sleep 0.2; done
  kill "$pid" 2>/dev/null
  rm -f "$DIR/ready"
}

start() {
  [[ $# -gt 0 ]] || { echo "start <App.app | executable> [--env NAME=VALUE]... [--front] [-- app arguments]" >&2; return 2; }
  local app="$1" front=0
  shift
  local envs=() args=()
  while [[ $# -gt 0 ]]; do
    case "$1" in
      --env) [[ $# -ge 2 ]] || { echo "--env needs NAME=VALUE" >&2; return 2; }; envs+=("$2"); shift 2 ;;
      --front) front=1; shift ;;
      --) shift; args=("$@"); break ;;
      *) echo "unknown option $1" >&2; return 2 ;;
    esac
  done
  stop
  # Only drive mode's own files are cleared: the directory may hold other things.
  rm -rf "$DIR/in" "$DIR/out" "$DIR/shots" "$DIR/ready"
  mkdir -p "$DIR"
  if [[ -d "$app" && "$app" == *.app ]]; then
    local open_args=(-n)
    [[ $front == 1 ]] || open_args+=(-g)
    for e in ${envs[@]+"${envs[@]}"}; do open_args+=(--env "$e"); done
    open_args+=(--env "CARBON_DRIVE_DIR=$DIR" "$app")
    [[ ${#args[@]} -gt 0 ]] && open_args+=(--args "${args[@]}")
    open "${open_args[@]}" || return 1
  elif [[ -f "$app" && -x "$app" ]]; then
    env ${envs[@]+"${envs[@]}"} CARBON_DRIVE_DIR="$DIR" "$app" ${args[@]+"${args[@]}"} > "$DIR/app.log" 2>&1 &
    disown
  else
    echo "no app bundle or executable at $app" >&2
    return 1
  fi
  for _ in $(seq 1 600); do
    if running; then echo "running in drive mode (pid $(cat "$DIR/ready")), screenshots in $DIR/shots"; return 0; fi
    sleep 0.1
  done
  echo "the app did not start drive mode in 60s: is DriveMode.AttachIfRequested called in this build?" >&2
  return 1
}

case "${1:-}" in
  start) shift; start "$@" ;;
  stop) stop ;;
  status) if running; then echo "running (pid $(cat "$DIR/ready")) in $DIR"; else echo "not running ($DIR)"; exit 1; fi ;;
  dir) echo "$DIR" ;;
  "")
    if [[ -t 0 ]]; then sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'; exit 2; fi
    lines=()
    while IFS= read -r line || [[ -n "$line" ]]; do lines+=("$line"); done
    [[ ${#lines[@]} -gt 0 ]] || exit 0
    send "${lines[@]}" ;;
  *) send "$@" ;;
esac
