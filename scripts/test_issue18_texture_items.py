#!/usr/bin/env python3
"""Pin the three texture items crhy/rhYciv#18 reported, on the shipped art.

The issue's three screenshots (a build predating the standalone clean-room pass)
reported:

  1. the status / side panel as black checkerboard garbage -- the MGE ``ICONS``
     wallpaper failing to resolve for the standalone ruleset;
  2. stippled white borders around special-resource tiles -- the procedural
     fallback circle ``build_terrain1`` draws into a slot that has no painting;
  3. a gold-diamond checker on the menu bar / dialog frames -- the classic
     wallpaper, since superseded by the standalone flat fill and the painted
     stone chrome ``ImageUtils.TryBuildStoneWallpaper`` cuts from
     ``Backgrounds/stonetexture.png``.

``scripts/test_special_markers.py`` pins the four #18 cutouts and the TERRAIN2
river row; ``scripts/check_background_art.py`` pins the four dialog/city
backgrounds. This pins the rest of #18 so a regression of any of them fails the
run:

  - every one of the 22 TERRAIN1 special cells (11 terrain rows x 2 slots) holds
    a painted cutout, not the fallback disc -- test_special_markers only checks
    the four markers the issue named, so a regression of any other slot (oasis,
    grain, bison, ...) would pass it unnoticed;
  - the MGE look's ``ICONS`` wallpaper rects (UI.Compact/CompactInterface.cs
    ``Outer`` 199,322,64,32 and ``Inner`` 298,190,32,32) resolve to opaque
    painted tiles, not the black garbage the side panel used to show;
  - the stone chrome input ``Backgrounds/stonetexture.png`` is present, at least
    ``StoneInnerTileSize * 2`` (448) square, and painted -- the sheet
    ImageUtils cuts the dialog frame and side panel from.

PIL and stdlib only; non-zero exit on any failure. ``--sheet``, ``--icons`` and
``--stone`` override the paths so the check can be run against a doctored sheet.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from PIL import Image

REPOSITORY = Path(__file__).resolve().parents[1]
SHEETS = REPOSITORY / "RaylibUI" / "FOSSart" / "Standalone"
ICONS = SHEETS / "ICONS.png"
STONE = SHEETS / "Backgrounds" / "stonetexture.png"

# One entry per terrain row of Standalone/TERRAIN1.png, in the builder's order
# (scripts/build_standalone_sheets.py TERRAIN_FILES). The grassland row appears
# twice, so the 20 Specials/*.png files cover all 22 cells.
TERRAIN_ROWS = (
    "desert", "plains", "grassland", "grassland", "hills", "mountains",
    "tundra", "glacier", "swamp", "jungle", "ocean",
)

# The two fallback ellipse fills build_terrain1 draws when Specials/ has no art
# for a slot (scripts/build_standalone_sheets.py build_terrain1).
DISC_YELLOW = (246, 205, 47)
DISC_GREY = (235, 235, 235)

# The fallback disc is an ~11x10 ellipse (~110 px). The smallest painted cell
# measured on master is 406 opaque px, so 200 separates a disc from art with a
# wide margin in both directions.
MIN_PAINTED_PIXELS = 200

# The MGE look's two ICONS wallpaper rects, as UI.Compact/CompactInterface.cs
# declares them. The side panel used to show black garbage when these did not
# resolve, so each must be opaque and carry more than one or two tones.
MGE_OUTER_RECT = (199, 322, 64, 32)
MGE_INNER_RECT = (298, 190, 32, 32)
MIN_CHROME_OPAQUE = 0.9
MIN_CHROME_COLOURS = 4
MAX_CHROME_BLACK = 0.7

# ImageUtils.StoneInnerTileSize is 224; TryBuildStoneWallpaper needs the sheet at
# least twice that on each side before it cuts the four interior crops.
STONE_MIN_SIDE = 448
STONE_MIN_COLOURS = 100
STONE_SAMPLE_STEP = 13

failures: list[str] = []


def check_special_cells(sheet_path: Path) -> None:
    """Every TERRAIN1 special cell must hold a painted cutout, not a disc."""
    if not sheet_path.exists():
        failures.append(f"terrain1: {sheet_path} is missing")
        return
    with Image.open(sheet_path) as opened:
        sheet = opened.convert("RGBA")
    if sheet.size != (586, 480):
        failures.append(f"terrain1: is {sheet.size}, expected the 586x480 sheet")
        return
    for row, name in enumerate(TERRAIN_ROWS):
        for slot, x in ((1, 131), (2, 196)):
            cell = sheet.crop((x, 1 + 33 * row, x + 64, 1 + 33 * row + 32))
            opaque = []
            for px in range(cell.width):
                for py in range(cell.height):
                    p = cell.getpixel((px, py))
                    if p[3] > 0:
                        opaque.append(p)
            count = len(opaque)
            if count < MIN_PAINTED_PIXELS:
                failures.append(
                    f"terrain1: {name} slot {slot} at ({x}, {1 + 33 * row}) holds "
                    f"{count} opaque pixels, not a painted cutout; build_terrain1 "
                    f"fell back to the disc because Specials/{name}_{slot}.png is "
                    f"missing or empty")
                continue
            disc = sum(1 for p in opaque if p[:3] in (DISC_YELLOW, DISC_GREY))
            if disc / count > 0.5:
                failures.append(
                    f"terrain1: {name} slot {slot} at ({x}, {1 + 33 * row}) is "
                    f"{disc / count:.0%} the flat fallback disc colour, not art")


def check_chrome_rects(icons_path: Path) -> None:
    """The MGE ICONS wallpaper rects must resolve to painted tiles."""
    if not icons_path.exists():
        failures.append(f"icons: {icons_path} is missing")
        return
    with Image.open(icons_path) as opened:
        sheet = opened.convert("RGBA")
    for label, rect_box in (("outer", MGE_OUTER_RECT), ("inner", MGE_INNER_RECT)):
        x, y, w, h = rect_box
        rect = sheet.crop((x, y, x + w, y + h))
        opaque = []
        for px in range(rect.width):
            for py in range(rect.height):
                p = rect.getpixel((px, py))
                if p[3] > 0:
                    opaque.append(p)
        opaque_fraction = len(opaque) / (rect.width * rect.height)
        if opaque_fraction < MIN_CHROME_OPAQUE:
            failures.append(
                f"icons: MGE {label} rect {rect_box} "
                f"is {opaque_fraction:.0%} opaque, not a resolved wallpaper tile "
                f"(the side panel showed black garbage when this failed)")
            continue
        colours = {p[:3] for p in opaque}
        if len(colours) < MIN_CHROME_COLOURS:
            failures.append(
                f"icons: MGE {label} rect carries {len(colours)} distinct colours, "
                f"not a painted tile")
        black = sum(1 for p in opaque if max(p[:3]) < 40)
        if black / len(opaque) > MAX_CHROME_BLACK:
            failures.append(
                f"icons: MGE {label} rect is {black / len(opaque):.0%} black, "
                f"the garbage the side panel used to show")


def check_stone_sheet(stone_path: Path) -> None:
    """The stone chrome input must be present, big enough and painted."""
    if not stone_path.exists():
        failures.append(
            f"stone: {stone_path} is missing; ImageUtils.TryBuildStoneWallpaper "
            f"would fall back to a flat fill and the dialog frames lose the stone chrome")
        return
    with Image.open(stone_path) as opened:
        sheet = opened.convert("RGB")
    if sheet.width < STONE_MIN_SIDE or sheet.height < STONE_MIN_SIDE:
        failures.append(
            f"stone: is {sheet.size}, needs at least {STONE_MIN_SIDE}x{STONE_MIN_SIDE} "
            f"(StoneInnerTileSize * 2) for the four interior crops")
        return
    colours = set()
    for px in range(0, sheet.width, STONE_SAMPLE_STEP):
        for py in range(0, sheet.height, STONE_SAMPLE_STEP):
            colours.add(sheet.getpixel((px, py))[:3])
    if len(colours) < STONE_MIN_COLOURS:
        failures.append(
            f"stone: {len(colours)} distinct colours on a {STONE_SAMPLE_STEP} px grid, "
            f"not a painted slate sheet")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sheet", type=Path, default=SHEETS / "TERRAIN1.png")
    parser.add_argument("--icons", type=Path, default=ICONS)
    parser.add_argument("--stone", type=Path, default=STONE)
    args = parser.parse_args()

    check_special_cells(args.sheet)
    check_chrome_rects(args.icons)
    check_stone_sheet(args.stone)

    if failures:
        for failure in failures:
            print(f"FAIL {failure}", file=sys.stderr)
        return 1
    print(f"issue #18 texture items ok: {len(TERRAIN_ROWS) * 2} special cells painted, "
          f"MGE chrome rects resolve, stone sheet present")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())