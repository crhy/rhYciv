#!/usr/bin/env python3
"""Draw the settler unit as one pioneer on the move, framed like its neighbours.

rhYciv#200: the shipped settlers sprite was the warrior's silhouette with the
sword painted off, so on the map a settler and a warrior read as the same blob.
The first answer (rq03) drew a whole family procession and then scaled it to
nearly fill the 300px canvas the way the chariot does - 290px of content where
the infantry neighbours run 120-133px. Every consumer fits the whole canvas into
the 64x48 unit box, so the family drew as a low wide smear with each figure a
third of the neighbours' size: rhY's rc2 "weird wrong settlers unit".

This generator composes the sprite the way the sheet's own infantry frames it -
warriors 133x237, engineers 120x240, phalanx 123x250, feet ~50px above the
canvas bottom - as a single pioneer walking out to found a city: a bedroll slung
over the shoulder, a staff planted in front, no weapons or shields anywhere. The
load and the warm palette keep it distinct from a warrior (the near-identical
fraction against warriors.png stays under the 0.10 guard in
scripts/test_settler_family_art.py).

It is deterministic (seeded) and hand-made per docs/notes/rhyciv-generated-art-direction.md:
every contour gets a fixed wobble and the figure is drawn pass by pass
(silhouettes, then their details) so the outlines join rather than stack. The
palette is the warm brown and ochre language of the rest of the unit art.

Usage:
    python3 scripts/generate_settler_family_art.py [out.png]
"""

from __future__ import annotations

import math
import random
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

CANVAS = 300
REPO = Path(__file__).resolve().parents[1]
DEFAULT_OUT = REPO / "RaylibUI" / "FOSSart" / "Units" / "settlers.png"

# Warm earth palette shared with the other unit art (measured off warriors.png,
# engineers.png and caravan.png): dark brown contour, ochre bodies, tan cloth.
OUTLINE = (46, 28, 14)
BODY = (150, 96, 52)
BODY_HI = (196, 140, 84)
BODY_LO = (96, 58, 30)
CLOTH = (124, 78, 40)
CLOTH_HI = (176, 120, 66)
SKIN = (188, 132, 86)
BUNDLE = (224, 206, 176)
BUNDLE_LO = (188, 164, 128)
WOOD = (120, 80, 44)
WOOD_LO = (78, 50, 26)


def wobble_poly(points, rng, amount=2.2):
    """Add a deterministic bend to a polygon so no edge sits ruler-straight."""
    out = []
    for x, y in points:
        out.append((x + rng.uniform(-amount, amount), y + rng.uniform(-amount, amount)))
    return out


def head(draw, cx, cy, r, rng):
    n = 14
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        rr = r + rng.uniform(-1.4, 1.4)
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    draw.polygon(pts, fill=SKIN)
    draw.polygon(pts, outline=OUTLINE)


def body(draw, cx, top, height, half_top, half_bottom, color, rng):
    """A slightly tapered torso/robe, hand-drawn on both sides."""
    left = [(cx - half_top + rng.uniform(-1.5, 1.5), top)]
    right = [(cx + half_top + rng.uniform(-1.5, 1.5), top)]
    steps = 3
    for i in range(1, steps + 1):
        t = i / steps
        y = top + height * t
        w = half_top + (half_bottom - half_top) * t
        left.append((cx - w + rng.uniform(-1.8, 1.8), y + rng.uniform(-1, 1)))
        right.append((cx + w + rng.uniform(-1.8, 1.8), y + rng.uniform(-1, 1)))
    poly = left + list(reversed(right))
    draw.polygon(poly, fill=color, outline=OUTLINE)
    # a lighter fold down one side so the flat body reads as cloth, not a slab
    draw.line((int(cx - half_top * 0.2), int(top + 3), int(cx - half_bottom * 0.4), int(top + height - 3)),
              fill=BODY_HI, width=max(1, int(half_top // 3)))


def bedroll_over_shoulder(draw, cx, cy, s, rng):
    """A rolled bedroll slung across the back - the settler's load, not a weapon."""
    rx, ry = 15 * s, 10 * s
    draw.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=BUNDLE, outline=OUTLINE)
    for off in (-ry // 2, 0, ry // 2):
        draw.line((int(cx - rx * 0.7), int(cy + off), int(cx + rx * 0.7), int(cy + off)),
                  fill=BUNDLE_LO, width=2)


def pioneer(draw, cx, ground, s, rng):
    """One pioneer walking out to found a city, at the sheet's infantry scale.

    The neighbours frame a single figure nearly edge to edge in the 300px canvas
    (warriors 133x237, engineers 120x240) and every consumer fits the whole canvas
    into the 64x48 unit box, so the figure is composed at that size directly:
    feet near the bottom, head near the top, a walking stride, the bedroll across
    the back and a staff planted in front. No weapons, no shield - the load is the
    thing that says settler.
    """
    leg_h = int(46 * s)
    torso_h = int(70 * s)
    head_r = int(15 * s)
    hip = ground - leg_h
    torso_top = hip - torso_h

    # legs in a walking stride: one planted forward, one trailing back
    draw.line((int(cx - 6 * s), hip, int(cx - 19 * s), ground), fill=BODY_LO,
              width=max(3, int(8 * s)))
    draw.line((int(cx + 6 * s), hip, int(cx + 22 * s), ground), fill=BODY_LO,
              width=max(3, int(8 * s)))

    body(draw, cx, torso_top, torso_h, 15 * s, 21 * s, CLOTH_HI, rng)

    # the bedroll goes on before the arm, so the shoulder joins it (join, not stack)
    bedroll_over_shoulder(draw, cx - 29 * s, torso_top + 9 * s, s, rng)

    # a neck so the head joins the torso rather than floating above it
    draw.rectangle((int(cx - 6 * s), int(torso_top - 6), int(cx + 6 * s), int(torso_top + 6)), fill=SKIN)
    head(draw, cx, torso_top - head_r + 5, head_r, rng)

    # the forward arm, hand on the staff; the staff is planted ahead of the stride
    draw.line((int(cx + 14 * s), int(torso_top + 8 * s), int(cx + 26 * s), int(hip - 6 * s)),
              fill=CLOTH_HI, width=max(2, int(7 * s)))
    draw.line((int(cx + 24 * s), int(torso_top - 4), int(cx + 50 * s), ground - 8),
              fill=WOOD, width=max(3, int(5 * s)))
    draw.line((int(cx + 24 * s), int(torso_top - 4), int(cx + 30 * s), int(torso_top + 14 * s)),
              fill=WOOD_LO, width=2)


def compose():
    rng = random.Random(0x2f44)
    img = Image.new("RGBA", (CANVAS, CANVAS), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    # Feet at 246 and the figure at scale 1.7 land the same framing the infantry
    # neighbours use: content ~155-167px wide at the 24-alpha edge, ~245px tall,
    # centred a little left of the canvas like warriors and engineers.
    pioneer(draw, 140, 246, 1.7, rng)

    return img


def apply_hand_edges(img):
    """Deterministic hand-drawn irregularity: displace alpha edges with smooth noise."""
    a = np.array(img)
    alpha = a[:, :, 3].astype(np.float64)
    # smooth low-frequency noise field
    nr = np.random.RandomState(0xb0b)
    field = nr.rand(24, 24) * 2 - 1
    fimg = Image.fromarray(((field + 1) * 127).astype(np.uint8)).resize((CANVAS, CANVAS), Image.BICUBIC)
    f = (np.array(fimg).astype(np.float64) - 127) / 127.0
    # only along alpha edges
    edge = (alpha > 20) & (alpha < 235)
    shift = (f * 1.6)
    a[:, :, 3] = np.clip(alpha + shift * (alpha > 0) * 90, 0, 255).astype(np.uint8)
    # soften the very hardest contour a touch, like a brush not a stencil
    out = Image.fromarray(a)
    small = out.filter(ImageFilter.SMOOTH)
    a2 = np.array(out).astype(np.float64)
    a3 = np.array(small).astype(np.float64)
    blend = np.where((alpha >= 20) & (alpha <= 235), 0.5, 0.0)[..., None]
    merged = a2 * (1 - blend) + a3 * blend
    return Image.fromarray(np.clip(merged, 0, 255).astype(np.uint8))


def main() -> int:
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_OUT
    img = compose()
    img = apply_hand_edges(img)
    # keep it keyed on a fully transparent background: alpha at (0,0) is 0
    a = np.array(img)
    a[0, 0, 3] = 0
    img = Image.fromarray(a)
    img.save(out, optimize=True)
    print(f"wrote {out} ({img.size[0]}x{img.size[1]})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())