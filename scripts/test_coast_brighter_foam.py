#!/usr/bin/env python3
"""Regression pin for #147 ("Coast should be a little brighter with a bit of
whiteish sea foam haze. At the transition point between water and land.").

The shore is drawn over the open sea and over the land it meets (see the
docstring of scripts/prepare_coast_tiles.py, which is the contract): a beach at
the waterline, a bright surf line on it, a whiteish foam haze just off it over
the water, and turquoise shallows fading out to open water. That is what makes
the coast read as brighter than the sea and softens the join to the land.

This checks the shipped art in RaylibUI/FOSSart/Terrain/Coast/ against that,
without regenerating anything. The game composites a sea tile as the painted
ocean (sea_i_j.png), the neighbour's own terrain cut by shoreland_###.png, and
shore_###.png over both; this reproduces that over the painted sea's own mean
colour and grassland's, then measures the band around the waterline:

a. the coast is brighter than the open sea: for every land mask the mean
   brightness of the transition band (BEACH ground px on the land side of the
   waterline to 22 px on the water side) is at least 1.4x the mean brightness
   of the painted open sea the shore is drawn over;
b. a whiteish foam haze sits over the water just off the waterline: at least
   10% of the haze band (0 to 22 ground px into the water) is white-ish, at
   brightness 170 and above and saturation 0.25 and below;
c. that haze is white, not tinted: the mean colour of those pixels has every
   channel at 180 and above, and no less blue than red.

Ground space is the 512x512 tile unsquashed; the art is ground space with y
halved, so a ground point (x, gy) sits at image pixel (x, gy/2).

Exit code 0 when every check passes, 1 otherwise.
"""

from __future__ import annotations

from pathlib import Path

import numpy as np
from PIL import Image

REPOSITORY = Path(__file__).resolve().parents[1]
COAST = REPOSITORY / "RaylibUI" / "FOSSart" / "Terrain" / "Coast"
TERRAIN = REPOSITORY / "RaylibUI" / "FOSSart" / "Terrain"

WIDTH, HEIGHT = 512, 256

# Ground-space corners of the tile (x, 2y), and the edges between them.
N, E, S, W = [np.array(p, dtype=np.float64)
              for p in [(256.0, 0.0), (512.0, 256.0), (256.0, 512.0), (0.0, 256.0)]]
EDGES = [(N, E), (E, S), (S, W), (W, N)]  # NE, SE, SW, NW
CORNER_EDGES = [(3, 0), (0, 1), (1, 2), (2, 3)]  # the two edges beside N, E, S, W

# The same numbers prepare_coast_tiles.py draws with, and the palette it uses.
LAND = 62.0
WOBBLE = 24.0
BEACH = 11.0
ROUNDING = 90.0
COAST_TERMS = [(1, 1, 0.4, 1.0), (3, -1, 2.1, 0.7), (2, 4, 4.4, 0.45), (5, 3, 1.3, 0.3),
               (-7, 5, 5.2, 0.2), (9, -7, 0.7, 0.12), (12, 10, 3.3, 0.08)]
FOAM = np.array([236.0, 244.0, 244.0])

MIN_BRIGHTER_RATIO = 1.4
HAZE_DEPTH = 22.0
MIN_HAZE_WHITE_FRACTION = 0.10
WHITE_BRIGHTNESS = 170.0
WHITE_SATURATION = 0.25
MIN_WHITE_CHANNEL = 180.0


def canonical(mask: int) -> int:
    for corner, (a, b) in enumerate(CORNER_EDGES):
        if mask & (1 << a) or mask & (1 << b):
            mask &= ~(1 << (4 + corner))
    return mask


def ground_grid() -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.mgrid[0:HEIGHT, 0:WIDTH].astype(np.float64)
    return xs + 0.5, (ys + 0.5) * 2.0


def diamond(gx: np.ndarray, gy: np.ndarray) -> np.ndarray:
    edge = (np.abs(gx - 256.0) + np.abs(gy - 256.0)) / 256.0
    return (edge <= 1.0 + 6.0 / 256.0).astype(np.float64)


def lattice_noise(gx: np.ndarray, gy: np.ndarray, terms) -> np.ndarray:
    total = np.zeros_like(gx)
    for a, b, phase, weight in terms:
        assert (a - b) % 2 == 0
        total += weight * np.sin(2.0 * np.pi * (a * gx + b * gy) / 512.0 + phase)
    return total


def segment_distance(gx, gy, a, b):
    d = b - a
    t = np.clip(((gx - a[0]) * d[0] + (gy - a[1]) * d[1]) / (d @ d), 0.0, 1.0)
    return np.hypot(gx - a[0] - t * d[0], gy - a[1] - t * d[1])


def smooth_min(a: np.ndarray, b: np.ndarray, k: float) -> np.ndarray:
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b + (a - b) * h - k * h * (1.0 - h)


def land_distance(mask: int, gx, gy) -> np.ndarray:
    parts = []
    for bit, (a, b) in enumerate(EDGES):
        if mask & (1 << bit):
            parts.append(segment_distance(gx, gy, a, b))
    for bit, corner in enumerate([N, E, S, W]):
        if mask & (1 << (4 + bit)):
            parts.append(np.hypot(gx - corner[0], gy - corner[1]))
    distance = parts[0]
    for part in parts[1:]:
        distance = smooth_min(distance, part, ROUNDING)
    return distance


def legal_masks() -> list[int]:
    return [m for m in range(256) if canonical(m) == m]


def load(name: str) -> np.ndarray:
    return np.asarray(Image.open(COAST / name).convert("RGBA"), dtype=np.float64)


def open_sea_colour() -> np.ndarray:
    """The painted ocean's own mean colour, over every tile the map can draw."""
    tiles = np.stack([
        np.asarray(Image.open(COAST / f"sea_{i}_{j}.png").convert("RGB"), dtype=np.float64)
        for i in range(8) for j in range(8)
    ])
    inside = diamond(*ground_grid()) > 0.5
    return tiles[:, inside].mean(axis=(0, 1))


def land_colour() -> np.ndarray:
    return np.asarray(
        Image.open(TERRAIN / "grassland.png").convert("RGB"), dtype=np.float64
    ).mean(axis=(0, 1))


def main() -> int:
    failures: list[str] = []

    masks = legal_masks()
    if len(masks) != 47:
        failures.append(f"the corner rule leaves {len(masks)} masks, not 47")

    gx, gy = ground_grid()
    wobble = lattice_noise(gx, gy, COAST_TERMS)
    wobble /= np.abs(wobble).max()
    inside = diamond(gx, gy) > 0.5
    sea = open_sea_colour()
    grass = land_colour()

    min_ratio = None
    min_fraction = None
    min_channel = None
    sea_brightness = sea.mean()
    for mask in masks:
        if mask == 0:
            continue
        for prefix in ("shore", "shoreland"):
            if not (COAST / f"{prefix}_{mask:03d}.png").exists():
                failures.append(f"{prefix}_{mask:03d}.png is not shipped")

        overlay = load(f"shore_{mask:03d}.png")
        land_mask = np.asarray(
            Image.open(COAST / f"shoreland_{mask:03d}.png").convert("L"), dtype=np.float64
        ) / 255.0

        # What the map draws: the painted sea, the neighbour's terrain cut to the
        # shore's land, and the beach/surf/shallows overlay over both.
        cut = land_mask[..., None]
        composite = sea * (1.0 - cut) + grass * cut
        alpha = overlay[:, :, 3:4] / 255.0
        composite = composite * (1.0 - alpha) + overlay[:, :, :3] * alpha

        # Signed distance from the waterline: negative on the land side.
        delta = land_distance(mask, gx, gy) - (LAND + WOBBLE * wobble)
        band = inside & (delta >= -BEACH) & (delta <= HAZE_DEPTH)
        haze = inside & (delta > 0.0) & (delta <= HAZE_DEPTH)

        brightness = composite.mean(axis=2)
        peak = composite.max(axis=2)
        saturation = (peak - composite.min(axis=2)) / np.maximum(peak, 1.0)
        white = haze & (brightness >= WHITE_BRIGHTNESS) & (saturation <= WHITE_SATURATION)

        ratio = brightness[band].mean() / sea_brightness
        fraction = int(white.sum()) / max(int(haze.sum()), 1)
        min_ratio = ratio if min_ratio is None else min(min_ratio, ratio)
        min_fraction = fraction if min_fraction is None else min(min_fraction, fraction)

        if ratio < MIN_BRIGHTER_RATIO:
            failures.append(
                f"shore_{mask:03d}'s transition band is only {ratio:.2f}x the open "
                f"sea, below {MIN_BRIGHTER_RATIO}"
            )
        if fraction < MIN_HAZE_WHITE_FRACTION:
            failures.append(
                f"shore_{mask:03d} has only {fraction:.1%} white-ish haze pixels over "
                f"the water at the waterline, below {MIN_HAZE_WHITE_FRACTION:.0%}"
            )
        if not white.any():
            failures.append(f"shore_{mask:03d} has no white-ish foam haze at all")
            continue
        mean_white = composite[white].mean(axis=0)
        min_channel = mean_white.min() if min_channel is None else min(min_channel, mean_white.min())
        if mean_white.min() < MIN_WHITE_CHANNEL:
            failures.append(
                f"shore_{mask:03d}'s foam haze is tinted, its dimmest channel is "
                f"{mean_white.min():.0f}, below {MIN_WHITE_CHANNEL:.0f}"
            )
        if mean_white[2] < mean_white[0]:
            failures.append(
                f"shore_{mask:03d}'s foam haze is not whiteish: blue {mean_white[2]:.0f} "
                f"is below red {mean_white[0]:.0f}"
            )

    print(f"land masks checked: {len(masks) - 1}")
    print(f"min transition-band brightness over the open sea: {min_ratio:.2f}")
    print(f"min white-ish haze fraction over the water: {min_fraction:.1%}")
    dimmest = "n/a" if min_channel is None else f"{min_channel:.0f}"
    print(f"min channel of the haze's mean colour: {dimmest} (foam {FOAM.astype(int)})")

    if failures:
        for failure in failures:
            print(f"FAIL: {failure}")
        return 1
    print("the coast is brighter than the sea and carries a whiteish foam haze")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())