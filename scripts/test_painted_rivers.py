#!/usr/bin/env python3
"""Check the shipped river tiles carry rhY's painted water, not a reconstruction.

crhy/rhYciv#146 ("Rivers still look ridiculous"): rhY painted river scenes, but
the game kept drawing the reconstructed dark band from the old committed tile.
The fix ships rhY's scenes under Rivers/painted/ and draws every tile from the
straightest of them (prepare_river_overlays.py), so the water on the map is the
water in the painting. This checks the art that landed, not the generator:

- Rivers/painted/ carries at least one scene with water in it;
- every legacy river mask and every mouth draws water of that colour: the
  median colour of its opaque water pixels is within 16 per channel of the
  median water colour across the shipped scenes. The old reconstruction sits
  near (29, 83, 106) and fails this; rhY's paint sits near (48, 142, 195).

Usage:
    python3 scripts/test_painted_rivers.py
"""

from __future__ import annotations

import sys
from pathlib import Path

import numpy as np
from PIL import Image

REPOSITORY = Path(__file__).resolve().parents[1]
OUT = REPOSITORY / "RaylibUI" / "FOSSart" / "Terrain" / "Overlays" / "Rivers"

# Opaque water pixels: fully opaque, and bluer than red as the paint is.
WATER_MIN_PIXELS = 200
# How far the tile's water median may sit from the painting's, per channel.
COLOR_TOLERANCE = 16


def water_pixels(rgb: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    return (alpha >= 250) & (rgb[..., 2] - rgb[..., 0] > 20)


def median_water(rgb: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    mask = water_pixels(rgb, alpha)
    return np.median(rgb[mask], axis=0)


def main() -> int:
    scenes = sorted((OUT / "painted").glob("*.png"))
    if not scenes:
        print("Error: no painted river scenes under Rivers/painted/", file=sys.stderr)
        return 1
    painted = []
    for scene in scenes:
        data = np.asarray(Image.open(scene).convert("RGBA")).astype(np.float64)
        if water_pixels(data[..., :3], data[..., 3]).sum() >= WATER_MIN_PIXELS:
            painted.append(data)
    if not painted:
        print("Error: none of the painted scenes carries water", file=sys.stderr)
        return 1
    target = median_water(np.concatenate([p[..., :3] for p in painted]),
                          np.concatenate([p[..., 3] for p in painted]))
    print(f"{len(painted)} painted scenes, water median {target.round().astype(int)}")

    failures: list[str] = []
    names = [f"river_mask_{mask:02d}.png" for mask in range(16)]
    names += [f"river_mouth_{direction}.png" for direction in ("ne", "se", "sw", "nw")]
    for name in names:
        data = np.asarray(Image.open(OUT / name).convert("RGBA")).astype(np.float64)
        rgb, alpha = data[..., :3], data[..., 3]
        if water_pixels(rgb, alpha).sum() < WATER_MIN_PIXELS:
            failures.append(f"{name} draws too little water")
            continue
        got = median_water(rgb, alpha)
        drift = float(np.abs(got - target).max())
        if drift > COLOR_TOLERANCE:
            failures.append(f"{name}: water {got.round().astype(int)} is {drift:.0f} "
                            f"from rhY's paint {target.round().astype(int)}")
    if failures:
        for failure in failures:
            print(f"Error: {failure}", file=sys.stderr)
        return 1
    print("painted river water check passed.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())