#!/usr/bin/env bash
# Builds what is out of date and starts the Link hub (Docs/Link/Demos.md §2).
#
#   Link/hub.sh                       the hub with its window
#   Link/hub.sh --session "6 Strikes To Notes"
#                                     ... with a hub session of Link/Sessions loaded
#   Link/hub.sh headless              the hub without a window (q and Enter to stop it)
#   Link/hub.sh headless --live       ... opening the ports Live uses ("Link Hub" both ways)
#   Link/hub.sh mock                  the mock of Live, for a hub already running
#   Link/hub.sh build                 build the window, the headless hub and the mock only
#
# Other options go to the program as they are (--local-only, --test-pattern, --port 47400;
# `Link/hub.sh headless --help` lists the headless hub's). The window's Open… and Save as…
# start in Link/Sessions.

set -euo pipefail
LINK="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP="$LINK/Hub/app"
TARGET="$LINK/target/release"
[ -f "$HOME/.cargo/env" ] && source "$HOME/.cargo/env"

say() { printf '\033[1mhub:\033[0m %s\n' "$*" >&2; }

# True when the binary is missing or a source of the workspace is newer than it.
stale() {
  local bin="$1"
  [ -x "$bin" ] || return 0
  [ -n "$(find "$LINK/Hub" "$LINK/Live/Mock" "$LINK/Cargo.toml" "$LINK/Cargo.lock" \
      \( -name target -o -name node_modules -o -name dist -o -name captures -o -name gen -o -name tests \) -prune -o \
      -type f -newer "$bin" -print -quit)" ]
}

build_app() {
  if stale "$TARGET/link-hub-app"; then
    say "building the window (release)"
    [ -d "$APP/node_modules" ] || (cd "$APP" && npm install --no-fund --no-audit)
    (cd "$APP" && npx tauri build --no-bundle)
    touch "$TARGET/link-hub-app"
  fi
}

build_cargo() { # package binary
  if stale "$TARGET/$2"; then
    say "building $2 (release)"
    (cd "$LINK" && cargo build --release -p "$1")
    touch "$TARGET/$2"
  fi
}

# --session NAME becomes --hub-session NAME, which the hub looks for in Link/Sessions.
ARGS=()
LIVE=0
mode="app"
case "${1:-}" in
  app|headless|mock|build) mode="$1"; shift ;;
  -h|--help) sed -n '2,14p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
esac
while [ $# -gt 0 ]; do
  case "$1" in
    --session) ARGS+=(--hub-session "$2"); shift 2 ;;
    --live) LIVE=1; shift ;;
    *) ARGS+=("$1"); shift ;;
  esac
done

case "$mode" in
  app)
    build_app
    say "starting the window; sessions in $LINK/Sessions"
    exec "$TARGET/link-hub-app" ${ARGS[@]+"${ARGS[@]}"}
    ;;
  headless)
    build_cargo link-hub link-hub
    if [ "$LIVE" = 1 ]; then ARGS=(--inputs "Link Hub" --outputs "Link Hub" ${ARGS[@]+"${ARGS[@]}"}); fi
    say "starting the headless hub (q and Enter to stop)"
    exec "$TARGET/link-hub" ${ARGS[@]+"${ARGS[@]}"}
    ;;
  mock)
    build_cargo link-mock link-mock
    exec "$TARGET/link-mock" ${ARGS[@]+"${ARGS[@]}"}
    ;;
  build)
    build_app
    build_cargo link-hub link-hub
    build_cargo link-mock link-mock
    say "built in $TARGET"
    ;;
esac
