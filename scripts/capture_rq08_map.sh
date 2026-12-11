#!/usr/bin/env bash
# rq08: capture the map view headlessly at a named zoom - unit scale, terrain
# edges, the polar row and tile seams are all judged from these frames.
# Usage: capture_rq08_map.sh <before|after> <zoom>
# Seed 1337, 4 civs, whole map revealed, same settings rhY reviewed.
set -euo pipefail

phase="${1:-after}"
zoom="${2:-2}"
repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_root"

dll="$repo_root/RaylibUI/bin/Debug/net9.0/RaylibUI.dll"
[[ -f "$dll" ]] || { echo "no build at $dll; build first" >&2; exit 1; }

out_dir="$repo_root/docs/screens/rq08"
scratch="$(mktemp -d "${TMPDIR:-/tmp}/rq08-$phase-z$zoom-XXXX")"
trap 'rm -rf "$scratch"' EXIT
mkdir -p "$out_dir"

export DOTNET_ROOT="${DOTNET_ROOT:-/home/rhy/.dotnet}"
export LIBGL_ALWAYS_SOFTWARE=1
export HOME=/home/rhy

env RHYCIV_AUTOSTART=1 RHYCIV_AUTOSTART_SEED=1337 RHYCIV_AUTOSTART_CIVS=4 \
    RHYCIV_AUTOSTART_REVEAL=1 RHYCIV_AUTOSTART_ZOOM="$zoom" \
    RHYCIV_WINDOW_SIZE=1920x1080 \
    RHYCIV_SHOT_DIR="$scratch" RHYCIV_SHOT_INTERVAL=2 \
    timeout 25 xvfb-run -a "$DOTNET_ROOT/dotnet" "$dll" >/dev/null 2>&1 || true

latest="$(ls -1t "$scratch"/*.png 2>/dev/null | head -1 || true)"
if [[ -z "$latest" ]]; then
    echo "no frame captured for $phase zoom $zoom" >&2
    exit 1
fi

cp "$latest" "$out_dir/$phase-zoom$zoom.png"
echo "captured $out_dir/$phase-zoom$zoom.png ($(identify -format '%wx%h' "$latest" 2>/dev/null || echo '?'))"