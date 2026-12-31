#!/usr/bin/env python3
"""The painted Mine improvement overlay must exist, be art, and be wired in.

crhy/rhYciv#3 bucket 10: the Mine improvement rendered the procedural
tile_mine() cell (a flat dark polygon with three grey spoil heaps) because
TerrainLoader.ImprovementsMap[Mining] had no FOSS override the way irrigation
and farmland do. This pins that:

* FOSSart/Terrain/Overlays/Improvements/mine.png is there, is the 512x256
  RGBA worked-ground canvas the other improvement overlays ship on, its corner
  is transparent, and it carries real painted art -- many distinct colours in
  the opaque region, not the handful of flat fills tile_mine draws;
* TerrainLoader actually reads it, the way ApplyFossFieldArt reads
  Improvements/irrigation.png and farmland.png, so the painted overlay reaches
  the map instead of the procedural cell.

It fails if the cutout is deleted, flattened to the procedural palette, or the
runtime override is missing. PIL and stdlib only; non-zero exit on any failure.
"""

from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image

REPOSITORY = Path(__file__).resolve().parents[1]
MINE = REPOSITORY / "RaylibUI" / "FOSSart" / "Terrain" / "Overlays" / "Improvements" / "mine.png"
TERRAIN_LOADER = REPOSITORY / "UI.Classic" / "ImageLoader" / "TerrainLoader.cs"

# The flat fills build_standalone_sheets.tile_mine draws: dark pit, two spoil
# heaps, one gold streak. A painted mine from the open-pit photo carries far
# more than this.
PROCEDURAL_FILLS = {(58, 50, 44), (28, 24, 21), (122, 116, 108), (70, 66, 60), (214, 186, 96)}
MIN_DISTINCT = 200

failures: list[str] = []


def check_overlay() -> None:
    if not MINE.exists():
        failures.append(f"mine: {MINE.relative_to(REPOSITORY)} is missing")
        return
    with Image.open(MINE) as image:
        if image.mode != "RGBA":
            failures.append(f"mine: is {image.mode}, expected keyed RGBA")
            return
        if image.size != (512, 256):
            failures.append(f"mine: is {image.size}, expected the 512x256 overlay canvas")
            return

        alpha = image.getchannel("A")
        bbox = alpha.getbbox()
        if bbox is None:
            failures.append("mine: is fully transparent")
            return
        if alpha.getpixel((0, 0)) != 0:
            failures.append("mine: corner (0,0) is not transparent")
        if bbox[2] - bbox[0] < 200 or bbox[3] - bbox[1] < 100:
            failures.append(f"mine: alpha bbox {bbox} is too small to be a painted pit")

        rgba = image.load()
        distinct: set[tuple[int, int, int]] = set()
        for y in range(0, 256, 3):
            for x in range(0, 512, 3):
                r, g, b, a = rgba[x, y]
                if a > 0:
                    distinct.add((r, g, b))
        if len(distinct) < MIN_DISTINCT:
            failures.append(
                f"mine: only {len(distinct)} distinct colours in the opaque region, "
                f"expected at least {MIN_DISTINCT} (the procedural tile_mine has {len(PROCEDURAL_FILLS)} flat fills)")
        elif distinct == PROCEDURAL_FILLS:
            failures.append("mine: is exactly the flat tile_mine palette, not painted art")


def check_runtime_wiring() -> None:
    if not TERRAIN_LOADER.exists():
        failures.append(f"TerrainLoader.cs is missing at {TERRAIN_LOADER}")
        return
    text = TERRAIN_LOADER.read_text()
    if "mine.png" not in text:
        failures.append(
            "TerrainLoader.cs does not read Improvements/mine.png, so the Mine "
            "improvement still renders the procedural tile_mine cell")


def main() -> int:
    check_overlay()
    check_runtime_wiring()
    if failures:
        for failure in failures:
            print(f"FAIL {failure}", file=sys.stderr)
        return 1
    print("mine overlay ok: painted 512x256 cutout, wired into TerrainLoader")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())