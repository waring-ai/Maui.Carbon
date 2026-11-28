#!/usr/bin/env bash
# Drives a running Relay from the shell, as tools/gallery-drive.sh drives the gallery (the same commands and targets),
# plus Relay's own: open <route> [issue key] (signs in first), panel <name>, about, back, login, signin, theme <name>.
#
#   tools/relay-drive.sh start [--build] [--config Release|Debug]     launch Relay in drive mode (on the login page)
#   tools/relay-drive.sh 'open issues' 'tap "Filter"' 'shot filter'    run commands in order, print results
#   tools/relay-drive.sh help                                          list the commands
#   tools/relay-drive.sh stop
#
# Screenshots go to out/relay-drive/shots (CARBON_DRIVE_DIR moves the whole directory). Mock latency stays on, so loading
# states show as a user sees them. Must run outside any sandbox with window-server access.
CARBON_DRIVE_APP=relay exec "$(dirname "$0")/gallery-drive.sh" "$@"
