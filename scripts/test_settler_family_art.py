#!/usr/bin/env python3
"""Guard the settler unit art (rhYciv#200, rhY's rc2 feedback): distinct from
warriors, and framed like the sheet's other infantry.

PIL + stdlib only; exits non-zero on any failure. Checks, in order:

  1. RaylibUI/FOSSart/Units/settlers.png is RGBA 300x300, keyed on a transparent
     background (alpha == 0 at (0,0)), with a non-empty alpha bounding box.
  2. It is framed like its neighbours, not a wide smear: the bounding box is a
     tall figure (height >= 220px) no wider than 200px. The rc1 family
     procession scaled to 290px wide drew, once the whole 300px canvas was fit
     into the 64x48 unit box, as a low smear a third of the neighbours' height
     per figure - rhY's rc2 "weird wrong settlers unit". The neighbours run
     warriors 172x258 and engineers 152x260 at the 24-alpha edge.
  3. It is measurably distinct from warriors.png: the fraction of pixels that
     both sprites cover opaquely and are near-identical (channel-sum diff
     <= 30) is <= 0.10. The old, warrior-cloned settlers measured 0.329.
  4. The clean-room sheet RaylibUI/FOSSart/Standalone/UNITS.png is up to date
     with the new art: its first unit cell (build_units index 0 == settlers, at
     (1,1), blue marker pixels at (6,0) and (0,32)) is opaque and contains the
     new settler's alpha silhouette.
"""

from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image

REPO = Path(__file__).resolve().parents[1]
SETTLERS = REPO / "RaylibUI" / "FOSSart" / "Units" / "settlers.png"
WARRIORS = REPO / "RaylibUI" / "FOSSart" / "Units" / "warriors.png"
UNITS = REPO / "RaylibUI" / "FOSSart" / "Standalone" / "UNITS.png"

MAX_DISTINCTNESS = 0.10
MAX_FRAMING_WIDTH = 200
MIN_FRAMING_HEIGHT = 220


def fail(msg: str) -> None:
    print(f"FAIL: {msg}")
    raise SystemExit(1)


def load(path: Path) -> Image.Image:
    if not path.exists():
        fail(f"missing file: {path.relative_to(REPO)}")
    return Image.open(path).convert("RGBA")


def alpha_bbox(im: Image.Image):
    return im.getchannel("A").getbbox()


def near_identical_fraction(a: Image.Image, b: Image.Image) -> float:
    """Fraction of pixels both sprites cover opaquely that are near-identical."""
    import numpy as np

    A = np.asarray(a).astype(int)
    B = np.asarray(b).astype(int)
    both = (A[:, :, 3] > 0) & (B[:, :, 3] > 0)
    if not both.any():
        return 0.0
    diff = np.abs(A[:, :, :3] - B[:, :, :3]).sum(axis=2)
    near = (diff <= 30) & both
    return near.sum() / both.sum()


def contain(source: Image.Image, size: tuple[int, int], padding: int = 0) -> Image.Image:
    """Same fit-to-cell placement build_standalone_sheets.contain() uses."""
    source = source.convert("RGBA")
    bounds = source.getchannel("A").getbbox()
    if bounds:
        source = source.crop(bounds)
    available = (max(1, size[0] - 2 * padding), max(1, size[1] - 2 * padding))
    source.thumbnail(available, Image.Resampling.LANCZOS)
    result = Image.new("RGBA", size, (0, 0, 0, 0))
    result.alpha_composite(source, ((size[0] - source.width) // 2, size[1] - padding - source.height))
    return result


def check_sheet_has_new_art(settlers: Image.Image) -> None:
    units = load(UNITS)
    # build_units index 0 sits at cell (1,1); its two marker pixels are the
    # (6,0) and (0,32) blues that delimit the cell on the sheet.
    if units.getpixel((6, 0)) != (0, 0, 255, 255):
        fail("UNITS.png first-cell marker at (6,0) is not the expected blue")
    if units.getpixel((0, 32)) != (0, 0, 255, 255):
        fail("UNITS.png first-cell marker at (0,32) is not the expected blue")

    cell = contain(settlers, (64, 48), 1)
    cell_alpha = cell.getchannel("A")
    cell_px = cell_alpha.load()
    units_px = units.getchannel("A").load()
    missing = 0
    covered = 0
    for y in range(cell.height):
        for x in range(cell.width):
            if cell_px[x, y] > 24:
                covered += 1
                if units_px[1 + x, 1 + y] <= 0:
                    missing += 1
    if covered == 0:
        fail("settler silhouette projects to nothing in the UNITS.png cell")
    if missing:
        fail(f"UNITS.png first cell is stale: {missing} of {covered} settler pixels "
             f"are not opaque there (run scripts/build_standalone_sheets.py)")


def main() -> int:
    if SETTLERS.suffix != ".png":
        fail("unexpected path")

    settlers = load(SETTLERS)
    if settlers.size != (300, 300):
        fail(f"settlers.png must be 300x300, is {settlers.size}")
    if settlers.mode != "RGBA":
        fail(f"settlers.png must be RGBA, is {settlers.mode}")
    if settlers.getpixel((0, 0))[3] != 0:
        fail("settlers.png must be keyed on a transparent background (alpha at (0,0) != 0)")

    bbox = alpha_bbox(settlers)
    if not bbox:
        fail("settlers.png has an empty alpha bounding box (fully transparent)")
    width = bbox[2] - bbox[0]
    height = bbox[3] - bbox[1]
    print(f"  alpha bbox = {bbox}, size {width}x{height}")

    if width > MAX_FRAMING_WIDTH or height < MIN_FRAMING_HEIGHT:
        fail(f"settlers.png is framed like a wide smear, not like its neighbours: "
             f"{width}x{height}px (neighbours: warriors 172x258, engineers 152x260; "
             f"limits: width <= {MAX_FRAMING_WIDTH}, height >= {MIN_FRAMING_HEIGHT})")
    print(f"  framing is a tall figure like the infantry neighbours ({width}x{height})")

    warriors = load(WARRIORS)
    frac = near_identical_fraction(settlers, warriors)
    if frac > MAX_DISTINCTNESS:
        fail(f"settlers still look like warriors: {frac:.3f} of covered pixels near-identical "
             f"(must be <= {MAX_DISTINCTNESS}; old art measured 0.329)")
    print(f"  near-identical vs warriors = {frac:.3f} (limit {MAX_DISTINCTNESS})")

    check_sheet_has_new_art(settlers)
    print("  UNITS.png first cell contains the new settler")

    print("OK: settler art is distinct from warriors, framed like its neighbours, and the sheet is fresh")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
