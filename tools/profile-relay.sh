#!/usr/bin/env bash
# Walks Relay (Mac Catalyst) under a JetBrains profiler and reports per-stop timings: signs in, visits every screen in
# side-nav order with the issue and create-issue screens, then opens each header panel, the About modal, the issues filter
# and the delete and new-project modals. Same options and output as tools/profile-gallery.sh (see its --help):
#   tools/profile-relay.sh --profiler none [--category Screens|Overlays] [--pages issues,board] [--passes 2] [--no-build]
# Output goes to out/profile/<timestamp> unless --out says otherwise. Needs window-server access (a logged-in terminal).
exec "$(dirname "$0")/profile-gallery.sh" --app relay "$@"
