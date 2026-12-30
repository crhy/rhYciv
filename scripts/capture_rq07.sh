#!/usr/bin/env bash
# rq07: capture the review scenes through the game's own headless capture harness
# at a named window size, so text sharpness and dialog layout can be judged at
# the resolution they were reported on. Usage: capture_rq07.sh <before|after> [WxH]
#   before 3840x2160   -> docs/screens/rq07/before-4k-<scene>.png
#   after  3840x2160   -> docs/screens/rq07/after-4k-<scene>.png
#   after  1600x900    -> docs/screens/rq07/after-1600x900-<scene>.png
# Run a Release build first, then this.
set -euo pipefail

phase="${1:-after}"
resolution="${2:-3840x2160}"
repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_root"

dll="$repo_root/RaylibUI/bin/Release/net9.0/RaylibUI.dll"
[[ -f "$dll" ]] || { echo "no build at $dll; build first" >&2; exit 1; }

if [[ "$resolution" == "3840x2160" ]]; then
    tag="4k"
else
    tag="$resolution"
fi

out_dir="$repo_root/docs/screens/rq07"
scratch_root="/media/rhy/data/fleet-tmp/opencode/rq07-scratch"
mkdir -p "$scratch_root"
scratch="$(mktemp -d "$scratch_root/$phase-XXXX")"
trap 'rm -rf "$scratch"' EXIT
mkdir -p "$out_dir"

export DOTNET_ROOT="${DOTNET_ROOT:-/home/rhy/.dotnet}"
export LIBGL_ALWAYS_SOFTWARE=1
export HOME=/home/rhy
export RHYCIV_WINDOW_SIZE="$resolution"

run_scene() {
    local scene="$1"; shift
    local shot_dir="$scratch/$scene"
    mkdir -p "$shot_dir"
    # One bounded run; the harness writes a frame per interval.
    env "$@" RHYCIV_SHOT_DIR="$shot_dir" RHYCIV_SHOT_INTERVAL=3 \
        timeout 45 xvfb-run -a -s "-screen 0 ${resolution}x24" \
        "$DOTNET_ROOT/dotnet" "$dll" >/dev/null 2>&1 || true
    local latest; latest="$(ls -1t "$shot_dir"/*.png 2>/dev/null | head -1 || true)"
    if [[ -z "$latest" ]]; then
        echo "no frame captured for $scene" >&2; return 1
    fi
    cp "$latest" "$out_dir/$phase-$tag-$scene.png"
    echo "captured $out_dir/$phase-$tag-$scene.png ($(identify -format '%wx%h' "$latest" 2>/dev/null || echo '?'))"
}

# Main menu: no autostart, so the game sits at the main menu screen.
run_scene main-menu || true

# The map: a generated game, nothing open over it.
RHYCIV_AUTOSTART=1 RHYCIV_AUTOSTART_SEED=1337 RHYCIV_AUTOSTART_CIVS=4 \
    run_scene map || true

# The city window: found a city and open its window.
RHYCIV_AUTOSTART=1 RHYCIV_AUTOSTART_SEED=1337 RHYCIV_TEST_CITY=1 \
    run_scene city-window || true

# City Founded, the harness popup (no picture): RHYCIV_TEST_POPUP=FOUNDED.
RHYCIV_AUTOSTART=1 RHYCIV_AUTOSTART_SEED=1337 RHYCIV_TEST_POPUP=FOUNDED \
    run_scene founded || true

# Leave the Game: RHYCIV_TEST_POPUP=REALLYQUIT.
RHYCIV_AUTOSTART=1 RHYCIV_AUTOSTART_SEED=1337 RHYCIV_TEST_POPUP=REALLYQUIT \
    run_scene reallyquit || true

# Foreign Ministry: meet every civilisation and open the ministry list.
RHYCIV_AUTOSTART=1 RHYCIV_AUTOSTART_SEED=1337 RHYCIV_TEST_DIPLOMACY=1 \
    run_scene diplomacy || true

# The Game menu dropdown, open.
RHYCIV_AUTOSTART=1 RHYCIV_AUTOSTART_SEED=1337 RHYCIV_OPEN_MENU=0 \
    run_scene menu-open || true

remaining=0
for scene in main-menu map city-window founded reallyquit diplomacy menu-open; do
    [[ -f "$out_dir/$phase-$tag-$scene.png" ]] || { echo "MISSING: $phase-$tag-$scene.png"; remaining=1; }
done
[[ $remaining -eq 0 ]] && echo "done: docs/screens/rq07/$phase-$tag-*.png" || exit 1