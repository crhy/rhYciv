#!/usr/bin/env python3
"""Key the Mine improvement overlay out of the project-original mine painting.

crhy/rhYciv#3 bucket 10: the Mine improvement (what a Settler builds on a
hill) rendered the procedural `tile_mine()` cell from build_standalone_sheets --
a flat dark polygon with three grey spoil heaps -- because
TerrainLoader.ImprovementsMap[Mining] had no FOSS override the way irrigation
and farmland do (ApplyFossFieldArt reads Improvements/irrigation.png and
farmland.png). FOSSart/Other/a-coal-mine-from-above.jpg is the project-original
open-pit painting the coal special (#18) is already keyed from; this keys the
same dark pit out of it and composes it onto the 512x256 worked-ground canvas
the other improvement overlays use, so the Mine reads as a real mine rather
than a vector shape.

Provenance (docs/ASSET-PROVENANCE.md): the source is a project-original painting
already shipped in RaylibUI/FOSSart/Other, the same input generate_special_cutouts
keys coal from. Nothing is traced or sampled from a commercial install.

Usage:
    python3 scripts/generate_mine_overlay.py [--check]
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

import generate_special_cutouts as gsc

REPOSITORY = Path(__file__).resolve().parents[1]
MINE_SOURCE = REPOSITORY / "RaylibUI" / "FOSSart" / "Other" / "a-coal-mine-from-above.jpg"
OUT_DIR = REPOSITORY / "RaylibUI" / "FOSSart" / "Terrain" / "Overlays" / "Improvements"
OUT = OUT_DIR / "mine.png"

# The worked-ground overlay canvas the other improvement overlays ship on
# (irrigation.png and farmland.png are 512x256), so the runtime
# TerrainLoader.ApplyFossFieldArt-style override and the compatibility sheet's
# 64x32 cell both fit it without a second aspect.
CANVAS = (512, 256)
# Longer side of the keyed mine inside the canvas, leaving a margin so the pit
# does not touch the edge the way a full-bleed photo would.
TARGET = 300

# Seed over the open pit in the 1024x1024 painting, the same window coal() uses.
SEED_ELLIPSE = (320, 760, 300, 220)


def mine_mask(rgb: np.ndarray) -> np.ndarray:
    """The dark open pit and coal benches: the darkest thing in the painting."""
    mx = np.maximum(np.maximum(rgb[..., 0], rgb[..., 1]), rgb[..., 2])
    return mx < 70


def build() -> Image.Image:
    if not MINE_SOURCE.exists():
        raise SystemExit(f"missing source painting: {MINE_SOURCE}")
    with Image.open(MINE_SOURCE) as loaded:
        photo = loaded.convert("RGB")
    rgb = np.asarray(photo).astype(np.float32)

    mask = mine_mask(rgb)
    component = gsc._subject_component(mask, SEED_ELLIPSE, "mine")

    # The same close-gap / round-off smoothing the special cutouts went through,
    # so no ruler-straight colour bands survive at the pit's edge.
    mask_image = Image.fromarray((component * 255).astype(np.uint8), "L")
    mask_image = mask_image.filter(ImageFilter.MaxFilter(9))
    mask_image = mask_image.filter(ImageFilter.MinFilter(7))
    mask_image = mask_image.filter(ImageFilter.MaxFilter(5))
    mask_image = mask_image.filter(ImageFilter.MinFilter(5))
    mask_image = mask_image.filter(ImageFilter.GaussianBlur(3.5))
    alpha = np.asarray(mask_image).astype(np.float32) / 255.0
    alpha = np.clip((alpha - 0.18) / 0.45, 0.0, 1.0)

    support = np.asarray(
        Image.fromarray((alpha * 255).astype(np.uint8), "L").filter(ImageFilter.BoxBlur(5))
    ).astype(np.float32) / 255.0
    alpha = alpha * np.clip((support - 0.2) / 0.25, 0.0, 1.0)
    if not (alpha > 0.2).any():
        raise SystemExit("mine: alpha collapsed after cleanup")

    cut = Image.fromarray(
        np.dstack([rgb, alpha * 255]).astype(np.uint8), "RGBA"
    ).crop(Image.fromarray((alpha * 255).astype(np.uint8), "L").getbbox())

    scale = TARGET / max(cut.size)
    cut = cut.resize(
        (max(1, round(cut.width * scale)), max(1, round(cut.height * scale))),
        Image.Resampling.LANCZOS,
    )
    hard = cut.getchannel("A").point(lambda v: 0 if v < 48 else v)
    cut.putalpha(hard)

    canvas = Image.new("RGBA", CANVAS, (0, 0, 0, 0))
    canvas.alpha_composite(cut, ((CANVAS[0] - cut.width) // 2, (CANVAS[1] - cut.height) // 2))

    bbox = canvas.getchannel("A").getbbox()
    if bbox is None:
        raise SystemExit("mine: empty overlay")
    print(f"  mine alpha bbox {bbox} on {CANVAS}")
    return canvas


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="fail if the shipped overlay is stale")
    args = parser.parse_args()

    overlay = build()
    if args.check:
        if not OUT.exists():
            print(f"missing {OUT.relative_to(REPOSITORY)}", file=sys.stderr)
            return 1
        with Image.open(OUT) as shipped:
            if shipped.convert("RGBA").tobytes() != overlay.tobytes():
                print(f"stale {OUT.relative_to(REPOSITORY)}; re-run "
                      "scripts/generate_mine_overlay.py", file=sys.stderr)
                return 1
        print(f"ok {OUT.relative_to(REPOSITORY)}")
        return 0

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    overlay.save(OUT, "PNG", optimize=True, compress_level=9)
    print(f"wrote {OUT.relative_to(REPOSITORY)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())