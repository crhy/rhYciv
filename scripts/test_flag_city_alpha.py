#!/usr/bin/env python3
"""Regression check for issue #148: FOSS flag and city art must carry real alpha.

The chroma-key work described on #146 converts each painted scene RGB->RGBA so
the alpha sticks and clips it to the isometric diamond, so the flag/city art no
longer renders as a solid opaque field. #148 reported "some pink mask coming
through", but the pink inside the *art* is legitimate flag colour (flag_04,
flag_07); the actual bug is the generation matte showing through the cut: either
as art that lost its alpha and shows the painting's matte field again, or as a
mauve fringe of matte still tinting the semi-transparent edge after the cut.

So this checks both. Every RaylibUI/FOSSart/Flags/flag_*.png and
Cities/*/city_*.png must be RGBA, keep transparent corners ((0,0) and
bottom-right alpha == 0) and hold a non-empty alpha bbox. On top of that, the
visible matte fringe -- the part-transparent edge pixels that still read magenta
once composited over white -- must stay a small fraction of the image's edge
length, so a sprite that arrives with its matte field still on it (a fringe that
runs to a large share of its edge) fails even though its corners are transparent.

Called from scripts/quality_gate.sh; run directly with
`python3 scripts/test_flag_city_alpha.py`. PIL, with numpy for the fringe maths
when it is installed; headless.
"""

from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image

try:
    import numpy as np
except ImportError:  # pragma: no cover - depends on the machine, not the code
    np = None

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / "RaylibUI" / "FOSSart"

PATTERNS = ("Flags/flag_*.png", "Cities/*/city_*.png")

# A sprite's matte fringe may cover at most this share of its edge length. The
# cleaned art sits near a third on its softest founding splash; a sprite that
# arrives with its matte field still on it runs the fringe along most of the edge.
FRINGE_RATIO_LIMIT = 0.5


def fringe_ratio(image: Image.Image) -> float:
    """Share of the image's edge length whose semi-transparent pixels still read
    magenta once composited over white -- the visible matte fringe (#148)."""
    data = np.asarray(image.convert("RGBA")).astype(np.float64)
    rgb, alpha = data[..., :3], data[..., 3]
    coverage = alpha / 255.0
    composite = rgb * coverage[..., None] + 255.0 * (1.0 - coverage[..., None])
    magenta = np.minimum(composite[..., 0], composite[..., 2]) - composite[..., 1]
    semi = (alpha > 10) & (alpha < 245)
    fringe = int((semi & (magenta > 25)).sum())
    bbox = image.getchannel("A").getbbox()
    perimeter = (bbox[2] - bbox[0] + bbox[3] - bbox[1]) * 2 if bbox else 1
    return fringe / perimeter


def check(path: Path) -> list[str]:
    """Return the reasons this file's alpha is broken (empty means it is fine)."""
    problems: list[str] = []
    with Image.open(path) as image:
        if image.mode != "RGBA":
            return [f"mode is {image.mode}, not RGBA (alpha was flattened away)"]
        alpha = image.getchannel("A")
        for corner, xy in (("top-left", (0, 0)),
                           ("bottom-right", (image.width - 1, image.height - 1))):
            if alpha.getpixel(xy) != 0:
                problems.append(f"{corner} alpha is {alpha.getpixel(xy)}, expected 0 "
                                "(matte field showing through)")
        if not alpha.getbbox():
            problems.append("alpha bbox is empty (fully transparent image)")
        if np is not None:
            ratio = fringe_ratio(image)
            if ratio > FRINGE_RATIO_LIMIT:
                problems.append(f"matte fringe covers {ratio:.0%} of the edge length "
                                f"(limit {FRINGE_RATIO_LIMIT:.0%}) -- the matte field is "
                                "still on the sprite")
    return problems


def main() -> int:
    checked = sorted(path for pattern in PATTERNS for path in ART.glob(pattern))
    if not checked:
        print(f"FAIL: no flag/city art found under {ART}", file=sys.stderr)
        return 1
    failed = 0
    for path in checked:
        problems = check(path)
        if problems:
            failed += 1
            for problem in problems:
                print(f"FAIL: {path.relative_to(ROOT)}: {problem}", file=sys.stderr)
    print(f"flag/city alpha check: {len(checked)} files checked, "
          f"{len(checked) - failed} pass, {failed} fail")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
