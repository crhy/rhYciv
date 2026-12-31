#!/usr/bin/env python3
"""Draw the river tiles and river mouths.

Background
----------
A river is one picture per tile, chosen by which of the tile's four
edge-sharing neighbours also carry a river (or are sea): `TerrainSet.River[mask]`
with bit 0 NE, 1 SE, 2 SW, 3 NW -- the order `MapNavigationFunctions.
DirectNeighbours` yields. Each picture is also drawn at four gauges
(`river_mask_<mm>_<band>`, trickle to estuary); MapImage picks the gauge from
the tile's distance to the sea.

Earlier sets either swept a one-pixel cross-section of the paintings along each
spoke (every spoke a different slice, so the banks became orange stripes) or
dropped whole painted scenes onto tiles (nothing joined up). This one keeps the
painting and bends it:

- The painted channel is a straight, periodic rectangle: u runs along it, v
  across it, one bank mirrored. It is read from rhY's painted river scenes
  (`Rivers/painted/river_NN.png`, shipped with the art set): the straightest
  stroke supplies it, and its length is folded once along the channel so both
  tile edges land on the middle of the painting, where it is opaque.
- Every tile's river runs through the midpoints of the edges it crosses, and
  leaves each edge at right angles. A tile with two connections draws one smooth
  curve from edge to edge; three or four meet at the centre.
- The painting's position along the channel is zero at every tile edge, and its
  two banks are mirror images, so the pixels either side of a tile edge are the
  same pixels whatever shape the two tiles have. Neighbouring tiles join without
  a seam.
- Past the waterline the banks are no longer an opaque band pasted on the
  terrain: they fade out towards their outer edge, so the terrain shows through
  and the bank reads as damp ground blending into it.

River mouths are drawn on the sea tile and carry the channel through the beach
the coast draws there (prepare_coast_tiles.py), widening and fading into the
shallows. Over the sea there are no banks -- only the water, fading smoothly on
every side, so nothing draws a hard line across the mouth.

Output
------
RaylibUI/FOSSart/Terrain/Overlays/Rivers/river_mask_<00-15>[_<0-3>].png and
river_mouth_<ne|se|sw|nw>.png, 512x256 (the 64x32 tile at 8x).

Usage
-----
    python3 scripts/prepare_river_overlays.py [--preview out.png]
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image

from painted_strip import bilinear

REPOSITORY = Path(__file__).resolve().parents[1]
OUT = REPOSITORY / "RaylibUI" / "FOSSart" / "Terrain" / "Overlays" / "Rivers"
# rhY's painted river scenes, shipped with the art set so the game carries them
# whether or not rhYcivtextures is on disk. The straightest of them supplies the
# channel every tile is drawn from.
PAINTED = OUT / "painted"
LIVE_PAINTED = Path.home() / "rhYcivtextures" / "rivers"

WIDTH, HEIGHT = 512, 256
CENTRE = np.array([256.0, 256.0])
# Midpoint of each edge, in ground space (x, 2y).
ENDPOINTS = {
    "ne": np.array([384.0, 128.0]),
    "se": np.array([384.0, 384.0]),
    "sw": np.array([128.0, 384.0]),
    "nw": np.array([128.0, 128.0]),
}
FOUR = ["ne", "se", "sw", "nw"]

# How far the painted scene's own water runs either side of its centreline, and
# how far its banks reach, are measured from the painting (see Texture), not
# fixed here: every scene is a different size.

# Half-width of the water on the map, in ground px, for each gauge. The tile's
# edge is 362 ground px long. The steps are small: neighbouring tiles are
# usually a gauge apart and meet at their own widths. The water is narrower
# than the first cut -- a wide opaque band read as pasted on the terrain.
BANDS = [("trickle", 17.0), ("stream", 26.0), ("river", 30.0), ("estuary", 34.0)]
# The unbanded picture -- the fallback when the banded art is not installed,
# and the picture the river checks read the mouths against -- is the estuary
# gauge, so it and the mouths sample the channel at the same scale and agree
# at every edge.
LEGACY_BAND = 3

# Past the waterline the bank's alpha fades towards its outer edge, down to
# this fraction, so the terrain shows through and the bank reads as damp
# ground blending into it instead of a band laid on top.
BANK_ALPHA = 0.45

# The slant, in radians, at which every river crosses every tile edge.
CROSSING = 0.42


def ground_grid() -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.mgrid[0:HEIGHT, 0:WIDTH].astype(np.float64)
    return xs + 0.5, (ys + 0.5) * 2.0


def diamond(gx: np.ndarray, gy: np.ndarray) -> np.ndarray:
    """The tile's diamond, pushed out a few pixels.

    Neighbouring tiles then overlap along their shared edge instead of each
    fading to half there, which left a dark hairline on every edge.
    """
    edge = (np.abs(gx - 256.0) + np.abs(gy - 256.0)) / 256.0
    return (edge <= 1.0 + 6.0 / 256.0).astype(np.float64)


def water_half_width(along: np.ndarray, across: np.ndarray,
                     water: np.ndarray, stations: int = 12) -> float:
    """How far the painting's water runs either side of the stroke's centreline.

    Measured station by station along the stroke and taken as the median, so one
    wide bend does not set the width of the whole channel.
    """
    edges = np.linspace(along.min(), along.max(), stations + 1)
    widths = []
    for index in range(stations):
        inside = (along >= edges[index]) & (along < edges[index + 1]) & water
        if inside.sum() >= 5:
            widths.append(float(np.abs(across[inside]).max()))
    return float(np.median(widths)) if widths else 1.0


class Texture:
    """The painted channel as a periodic rectangle: u in [0, 1), v >= 0.

    Built from one of rhY's painted river scenes, keyed off its magenta matte.
    The scene's stroke is measured in ground space -- its axis and centre by SVD
    over the painted pixels -- and resampled into the rectangle: u runs along the
    stroke, v across it from the centreline to the painting's edge, taken from
    whichever side of the stroke carries more paint.

    A scene's stroke is shorter than a tile's channel, so u is folded back on
    itself once across the rectangle. Both tile edges then land on the middle of
    the stroke, where the painting is opaque, and the channel carries the
    painting through the tile instead of running off the end of it.
    """

    def __init__(self, scene: Image.Image, nu: int = 1024, nv: int = 192):
        data = np.asarray(scene.convert("RGBA")).astype(np.float64)
        painted_rgb, painted_alpha = data[..., :3], data[..., 3] / 255.0
        ys, xs = np.nonzero(painted_alpha > 0.5)
        ground = np.stack([xs + 0.5, (ys + 0.5) * 2.0], axis=1)
        centre = ground.mean(axis=0)
        _, _, vt = np.linalg.svd(ground - centre, full_matrices=False)
        axis, normal = vt[0], vt[1]
        along = (ground - centre) @ axis
        across = (ground - centre) @ normal
        water = painted_rgb[ys, xs, 2] - painted_rgb[ys, xs, 0] > 20

        # The painting's own measures, in its ground px.
        self.edge = float(np.abs(across).max())
        self.water = water_half_width(along, across, water)
        self.period = float(along.max() - along.min())

        # u along the stroke, folded once; v across it.
        u = -self.period / 2 + (np.arange(nu) + 0.5) / nu * 2 * self.period
        u = float(along.min()) + self.period - np.abs(self.period - np.mod(u, 2 * self.period))
        vv = (np.arange(nv) + 0.5) / nv * self.edge
        uu, vv = np.meshgrid(u, vv)

        rgb = np.zeros((nv, nu, 3))
        alpha = np.zeros((nv, nu))
        best = np.full((nv, nu), -1.0)
        for side in (1.0, -1.0):
            gx = centre[0] + uu * axis[0] + side * vv * normal[0]
            gy = centre[1] + uu * axis[1] + side * vv * normal[1]
            colour = bilinear(painted_rgb, gx, gy / 2.0)
            a = bilinear(painted_alpha, gx, gy / 2.0)
            take = a > best
            rgb[take] = colour[take]
            alpha[take] = a[take]
            best = np.where(take, a, best)
        # Smooth the painting along the stroke so its waterline runs on evenly:
        # two tiles meeting across an edge read the same painting position from
        # either side, and a jagged edge there reads as a seam between them.
        sigma = 4.0 * nu / (2 * self.period)      # in texture columns
        radius = int(3 * sigma)
        shifts = np.arange(-radius, radius + 1)
        weight = np.exp(-0.5 * (shifts / sigma) ** 2)
        weight /= weight.sum()
        smoothed_rgb = np.zeros_like(rgb)
        smoothed_alpha = np.zeros_like(alpha)
        for shift, w in zip(shifts, weight):
            smoothed_rgb += w * np.roll(rgb, shift, axis=1)
            smoothed_alpha += w * np.roll(alpha, shift, axis=1)
        rgb, alpha = smoothed_rgb, smoothed_alpha
        self.rgb = rgb
        self.alpha = alpha
        self.nu, self.nv = nu, nv

    def sample(self, u: np.ndarray, v: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        x = np.mod(u, 1.0) * self.nu
        y = np.clip(v, 0.0, self.edge) / self.edge * self.nv
        # Wrap the u axis by padding one column.
        rgb = np.concatenate([self.rgb, self.rgb[:, :1]], axis=1)
        alpha = np.concatenate([self.alpha, self.alpha[:, :1]], axis=1)
        colour = bilinear(rgb, x, y)
        a = bilinear(alpha, x, y) * (v < self.edge)
        return colour, a


def bank_fade(v: np.ndarray, water: float, edge: float) -> np.ndarray:
    """The bank's alpha past the waterline, fading towards its outer edge."""
    ramp = np.clip((edge - v) / (edge - water), 0.0, 1.0)
    return np.where(v > water, BANK_ALPHA + (1.0 - BANK_ALPHA) * ramp, 1.0)


def rotate(vector: np.ndarray, angle: float) -> np.ndarray:
    c, s = np.cos(angle), np.sin(angle)
    return np.array([c * vector[0] - s * vector[1], s * vector[0] + c * vector[1]])


def inward(endpoint: np.ndarray) -> np.ndarray:
    direction = CENTRE - endpoint
    return direction / np.hypot(*direction)


def curve_points(start: np.ndarray, end: np.ndarray, start_heading: np.ndarray,
                 end_heading: np.ndarray, reach: float, samples: int = 160) -> np.ndarray:
    """A cubic curve leaving ``start`` along ``start_heading`` and arriving at
    ``end`` from ``-end_heading``."""
    t = np.linspace(0.0, 1.0, samples)[:, None]
    length = np.hypot(*(end - start))
    p1 = start + start_heading * reach * length
    p2 = end + end_heading * reach * length
    return ((1 - t) ** 3 * start + 3 * (1 - t) ** 2 * t * p1
            + 3 * (1 - t) * t ** 2 * p2 + t ** 3 * end)


def crossing(endpoint: np.ndarray) -> np.ndarray:
    """The heading a river takes into the tile from this edge.

    Every river crosses every tile edge at the same slant, turned CROSSING from
    square to the edge. Turning the two tiles' inward headings by the same angle
    gives two halves of one straight line through the crossing point, so the
    river runs smoothly from tile to tile; and because it never crosses square,
    it does not straighten up at each edge and swell between them.
    """
    return rotate(inward(endpoint), CROSSING)


# How far a curve is carried straight on past a tile edge it crosses.
OVERRUN = 90.0


class Field:
    """Distance to a curve, and how far along it the nearest point is.

    A curve that ends on a tile edge is carried straight on past it, along the
    heading it crosses at, so that the bank just inside the edge still finds a
    point on the river beside it rather than the curve's end. (It would
    otherwise be painted from a single column of the painting, fanned out.) The
    tile beyond runs along the same line there, so the two agree.
    """

    def __init__(self, points: np.ndarray, gx: np.ndarray, gy: np.ndarray,
                 overrun_start: bool = True, overrun_end: bool = True):
        body = np.diff(points, axis=0)
        body_length = float(np.hypot(body[:, 0], body[:, 1]).sum())
        before = 0.0
        if overrun_start:
            heading = points[0] - points[1]
            heading /= np.hypot(*heading)
            points = np.vstack([points[0] + heading * OVERRUN, points])
            before = OVERRUN
        if overrun_end:
            heading = points[-1] - points[-2]
            heading /= np.hypot(*heading)
            points = np.vstack([points, points[-1] + heading * OVERRUN])
        segment = np.diff(points, axis=0)
        lengths = np.hypot(segment[:, 0], segment[:, 1])
        cumulative = np.concatenate([[0.0], np.cumsum(lengths)]) - before
        self.length = body_length
        best = np.full(gx.shape, np.inf)
        along = np.zeros(gx.shape)
        for (ax, ay), (dx, dy), start, seg_len in zip(points[:-1], segment,
                                                      cumulative[:-1], lengths):
            denominator = max(dx * dx + dy * dy, 1e-12)
            t = np.clip(((gx - ax) * dx + (gy - ay) * dy) / denominator, 0.0, 1.0)
            distance = np.hypot(gx - ax - t * dx, gy - ay - t * dy)
            closer = distance < best
            best = np.where(closer, distance, best)
            along = np.where(closer, start + t * seg_len, along)
        self.distance = best
        self.along = along


def build_fields(gx: np.ndarray, gy: np.ndarray) -> dict:
    fields = {}
    for name in FOUR:
        # To the centre, arriving square-on so three or four can meet there.
        points = curve_points(ENDPOINTS[name], CENTRE, crossing(ENDPOINTS[name]),
                              -inward(ENDPOINTS[name]), 0.45)
        fields[name] = Field(points, gx, gy, overrun_end=False)
    for i, first in enumerate(FOUR):
        for second in FOUR[i + 1:]:
            points = curve_points(ENDPOINTS[first], ENDPOINTS[second],
                                  crossing(ENDPOINTS[first]), crossing(ENDPOINTS[second]),
                                  0.42)
            fields[first + second] = Field(points, gx, gy)
    heading = np.array([1.0, -1.0]) / np.sqrt(2.0)
    fields["spring"] = Field(curve_points(CENTRE - heading * 70, CENTRE + heading * 70,
                                          rotate(heading, 0.6), rotate(-heading, 0.6), 0.4),
                             gx, gy, overrun_start=False, overrun_end=False)
    return fields


def edge_u(field, period: float, mirror: bool = False) -> np.ndarray:
    """The painting's position along a curve, measured from the nearest tile edge.

    Every channel curve starts (or, when mirrored, ends) on a tile edge, and a
    tile measures u from that edge, so two tiles meeting across an edge measure
    the same distance along the same straight crossing and sample the same point
    of the painting. A two-connection curve touches two edges; mirroring it about
    its middle keeps both ends reading from their own edge.
    """
    if mirror:
        return np.minimum(field.along, field.length - field.along) / period
    return field.along / period


def river_tile(texture: Texture, fields: dict, mask: int, half_width: float,
               gx: np.ndarray, gy: np.ndarray, with_bank_fade: bool = True) -> Image.Image:
    scale = half_width / texture.water         # map px per source px
    period = texture.period * scale            # one loop of the painting on the map
    connected = [FOUR[bit] for bit in range(4) if mask & (1 << bit)]

    # Each part: (field, u at every pixel, width factor at every pixel).
    parts = []
    if len(connected) == 2:
        field = fields[connected[0] + connected[1]]
        parts.append((field, edge_u(field, period, mirror=True), 1.0))
    elif len(connected) == 1:
        # A river's first tile: it rises here and thins to its source.
        field = fields[connected[0]]
        s = field.along / field.length
        taper = 1.0 - 0.6 * np.clip((s - 0.45) / 0.55, 0.0, 1.0) ** 1.5
        parts.append((field, edge_u(field, period), taper))
    elif not connected:
        field = fields["spring"]
        s = field.along / field.length
        taper = 0.45 + 0.55 * np.sin(np.pi * s)
        parts.append((field, edge_u(field, period), taper))
    else:
        for name in connected:
            field = fields[name]
            parts.append((field, edge_u(field, period), 1.0))

    best = np.full(gx.shape, np.inf)
    u_best = np.zeros(gx.shape)
    for field, u, width in parts:
        v = field.distance / (scale * width)
        closer = v < best
        best = np.where(closer, v, best)
        u_best = np.where(closer, u, u_best)

    rgb, alpha = texture.sample(u_best, best)
    if with_bank_fade:
        alpha = alpha * bank_fade(best, texture.water, texture.edge)
    alpha = alpha * diamond(gx, gy)
    return to_image(rgb, alpha)


def mouth_tile(texture: Texture, fields: dict, direction: str,
               gx: np.ndarray, gy: np.ndarray) -> Image.Image:
    """Drawn on the sea tile: the estuary carried through the beach and out.

    Along the same channel curve the river tile draws through this edge, and at
    the same painting position (the curve's position wraps just as the tile's
    does), so the two pictures agree where they meet. The mouth widens from the
    edge's midpoint and gives out into the shallows, fading smoothly on every
    side at once -- water and banks together, so nothing draws a hard line
    across the mouth. The widening only starts once the channel is clear of the
    edge, and the fade is done before the curve reaches the tile's centre, which
    is what keeps the channel a channel rather than a blob.
    """
    field = fields[direction]
    scale = BANDS[-1][1] / texture.water
    s = field.along
    flare = 1.0 + 1.3 * np.clip((s - 20.0) / 100.0, 0.0, 1.0) ** 1.6
    v = field.distance / (scale * flare)
    u = edge_u(field, texture.period * scale)
    rgb, alpha = texture.sample(u, v)
    fade = np.clip((135.0 - s) / 70.0, 0.0, 1.0)
    fade = fade * fade * (3 - 2 * fade)
    alpha = alpha * bank_fade(v, texture.water, texture.edge) * fade
    alpha = alpha * diamond(gx, gy)
    return to_image(rgb, alpha)


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    data = np.dstack([np.clip(rgb, 0, 255), np.clip(alpha * 255.0, 0, 255)]).astype(np.uint8)
    return Image.fromarray(data, "RGBA")


def painted_scenes() -> list[Path]:
    """rhY's painted river scenes: the live folder when it has any, the shipped
    copies otherwise."""
    for directory in (LIVE_PAINTED, PAINTED):
        scenes = sorted(directory.glob("*.png"))
        if scenes:
            return scenes
    raise SystemExit(f"no painted river scenes in {LIVE_PAINTED} or {PAINTED}")


def straightest(scenes: list[Path]) -> Path:
    """The scene whose stroke is longest against its width: the one that reads
    as a channel rather than as a bend of one."""
    def aspect(path: Path) -> float:
        alpha = np.asarray(Image.open(path).convert("RGBA"))[..., 3]
        ys, xs = np.nonzero(alpha > 128)
        ground = np.stack([xs + 0.5, (ys + 0.5) * 2.0], axis=1)
        centre = ground.mean(axis=0)
        _, _, vt = np.linalg.svd(ground - centre, full_matrices=False)
        along = (ground - centre) @ vt[0]
        across = (ground - centre) @ vt[1]
        return float((along.max() - along.min()) / max(np.abs(across).max(), 1.0))

    return max(scenes, key=aspect)


def build(preview: Path | None) -> int:
    scene = straightest(painted_scenes())
    texture = Texture(Image.open(scene).convert("RGBA"))
    gx, gy = ground_grid()
    fields = build_fields(gx, gy)
    print(f"  river: drawing from {scene.name} (water {texture.water:.0f} px, "
          f"banks to {texture.edge:.0f} px, stroke {texture.period:.0f} px)")

    images: dict[str, Image.Image] = {}
    for band, (_, half_width) in enumerate(BANDS):
        for mask in range(16):
            image = river_tile(texture, fields, mask, half_width, gx, gy)
            images[f"river_mask_{mask:02d}_{band}.png"] = image
            if band == LEGACY_BAND:
                images[f"river_mask_{mask:02d}.png"] = image
    for direction in FOUR:
        images[f"river_mouth_{direction}.png"] = mouth_tile(texture, fields, direction, gx, gy)

    OUT.mkdir(parents=True, exist_ok=True)
    for name, image in images.items():
        image.save(OUT / name, optimize=True)
    print(f"  river: wrote {len(images)} sprites to {OUT}")
    if preview is not None:
        write_preview(images, preview)
    return 0


def write_preview(images: dict[str, Image.Image], target: Path) -> None:
    """A little map with rivers winding to the sea, to judge the joins by eye."""
    bits = {"ne": 1, "se": 2, "sw": 4, "nw": 8}
    step = {"ne": (1, -1), "se": (1, 1), "sw": (-1, 1), "nw": (-1, -1)}
    opposite = {"ne": "sw", "se": "nw", "sw": "ne", "nw": "se"}
    river: dict[tuple[int, int], int] = {}
    flow: dict[tuple[int, int], int] = {}
    sea = set()

    def run(start, course):
        tiles = [start]
        for move in course:
            dx, dy = step[move]
            tiles.append((tiles[-1][0] + dx, tiles[-1][1] + dy))
        sea.add(tiles[-1])
        for index, tile in enumerate(tiles[:-1]):
            mask = river.get(tile, 0) | bits[course[index]]
            if index > 0:
                mask |= bits[opposite[course[index - 1]]]
            river[tile] = mask
            flow[tile] = min(flow.get(tile, 99), len(tiles) - 2 - index)

    run((2, 2), ["se", "se", "ne", "se", "se", "sw", "se", "se"])
    run((6, 2), ["sw", "sw", "se"])        # a tributary joining the first
    run((7, 5), ["ne"])                    # a one-tile river into the sea
    canvas = Image.new("RGBA", (WIDTH * 5, HEIGHT * 6), (0, 0, 0, 255))
    grass = Image.new("RGBA", (WIDTH, HEIGHT), (96, 124, 52, 255))
    water = Image.new("RGBA", (WIDTH, HEIGHT), (30, 70, 118, 255))
    gx, gy = ground_grid()
    shape = Image.fromarray((diamond(gx, gy) * 255).astype(np.uint8), "L")
    for ty in range(-1, 13):
        for tx in range(-1, 11):
            if (tx + ty) % 2:
                continue
            position = (tx * WIDTH // 2, ty * HEIGHT // 2)
            canvas.paste(water if (tx, ty) in sea else grass, position, shape)
            if (tx, ty) in river:
                band = max(0, len(BANDS) - 1 - flow[(tx, ty)])
                canvas.alpha_composite(images[f"river_mask_{river[(tx, ty)]:02d}_{band}.png"],
                                       position)
    for (tx, ty) in sea:
        for name, (dx, dy) in step.items():
            if river.get((tx + dx, ty + dy), 0) & bits[opposite[name]]:
                canvas.alpha_composite(images[f"river_mouth_{name}.png"],
                                       (tx * WIDTH // 2, ty * HEIGHT // 2))
    canvas.convert("RGB").save(target)
    print(f"  preview: {target}")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--preview", type=Path)
    args = parser.parse_args()
    return build(args.preview)


if __name__ == "__main__":
    raise SystemExit(main())
