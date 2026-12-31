#!/usr/bin/env bash

set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

if command -v dotnet >/dev/null 2>&1; then
    dotnet_cmd="$(command -v dotnet)"
elif [[ -x "${HOME}/.dotnet/dotnet" ]]; then
    dotnet_cmd="${HOME}/.dotnet/dotnet"
else
    echo "Error: .NET 9 SDK was not found in PATH or ${HOME}/.dotnet." >&2
    exit 1
fi

if command -v python3 >/dev/null 2>&1; then
    python_cmd="$(command -v python3)"
elif command -v python >/dev/null 2>&1; then
    python_cmd="$(command -v python)"
else
    echo "Error: Python 3 was not found in PATH." >&2
    exit 1
fi

cd "$repo_root"

echo "Auditing redistributable assets..."
"$python_cmd" scripts/generate_asset_manifest.py --check

echo "Checking for leftover generation matte in the art..."
"$python_cmd" scripts/clean_matte_fringe.py --check

echo "Checking that the dialog and city-screen backgrounds are painted..."
"$python_cmd" scripts/check_background_art.py --check

echo "Checking that the map-marker cutouts are present and fresh..."
"$python_cmd" scripts/import_map_markers.py --check

echo "Checking the settler art is a family, not a warrior clone..."
"$python_cmd" scripts/test_settler_family_art.py

echo "Checking that the painted special-resource markers are present and keyed..."
"$python_cmd" scripts/test_special_markers.py

echo "Verifying Civilopedia text..."
"$python_cmd" scripts/build_civilopedia_text.py --check

echo "Checking the Flatpak offline NuGet mirror..."
"$python_cmd" scripts/check_flatpak_sources.py

echo "Checking that the build version and the AppStream version agree..."
"$python_cmd" scripts/check_version_consistency.py

echo "Checking the mountain Gold special is the painted cutout, not the flat disc (#150)..."
"$python_cmd" scripts/test_gold_icon_cutout.py

echo "Checking that the flag and city art carries its alpha mask..."
"$python_cmd" scripts/test_flag_city_alpha.py

echo "Checking the rounded corner-disc shore masks and land masks..."
"$python_cmd" scripts/test_corner_disc_masks.py

echo "Checking that the coast tiles join across shared edges and cut their shallows (#155)..."
"$python_cmd" scripts/test_coast_edge_join_shallows.py

echo "Checking the coast is brighter than the sea and carries a whiteish foam haze (#147)..."
"$python_cmd" scripts/test_coast_brighter_foam.py

echo "Checking that the river art joins across tile edges..."
"$python_cmd" scripts/test_river_edge_join_strips.py

echo "Checking the river gauges deepen and the mouths carry the channel..."
"$python_cmd" scripts/test_river_gauges_mouths.py

echo "Restoring dependencies..."
"$dotnet_cmd" restore rhYciv.sln

echo "Building solution..."
"$dotnet_cmd" build rhYciv.sln --no-restore

echo "Running tests..."
"$dotnet_cmd" test rhYciv.sln --no-build

echo "Checking that every window and map redraw hands its textures back..."
"$python_cmd" scripts/texture_leak_check.py

echo "Checking that the leak check finds the built program on this platform..."
"$python_cmd" scripts/test_texture_leak_check.py

echo "Quality gate passed."
