#!/usr/bin/env python3
"""Verify the #176 founding-city splash fix: crisp 900px splashes ship and BuildCity draws them.

The FOUNDED popup used to stretch a 64x48 sheet cell ~12x, smearing the image.
f247 fixed it by cutting 900x900 splashes from the city paintings and wiring
BuildCity.cs to draw SplashImage ?? MapImage. This test proves the fix: every
culture has 8 splashes, all 900x900 RGBA with transparent corners, and
BuildCity.cs:174 draws the splash, not the sheet cell.
"""

from pathlib import Path
from PIL import Image
import re
import sys

REPO = Path(__file__).resolve().parents[1]
CITIES = REPO / "RaylibUI" / "FOSSart" / "Cities"
BUILDCITY = REPO / "RaylibUI" / "RunGame" / "Commands" / "Orders" / "BuildCity.cs"

CULTURES = ["Aztec", "German", "Greek", "Japanese", "London", "USA"]

failures = []

# Check all 48 splashes exist, are 900x900 RGBA, have transparent corners
for culture in CULTURES:
    for i in range(1, 9):
        splash = CITIES / culture / f"city_splash_{i:02d}.png"
        if not splash.exists():
            failures.append(f"{culture}/city_splash_{i:02d}.png missing")
            continue
        
        with Image.open(splash) as img:
            if img.size != (900, 900):
                failures.append(f"{culture}/city_splash_{i:02d}.png is {img.size}, expected 900x900")
            if img.mode != "RGBA":
                failures.append(f"{culture}/city_splash_{i:02d}.png is {img.mode}, expected RGBA")
            
            # Check transparent corner (alpha < 128 at pixel 0,0)
            alpha = img.getchannel("A")
            corner_alpha = alpha.getpixel((0, 0))
            if corner_alpha >= 128:
                failures.append(f"{culture}/city_splash_{i:02d}.png corner alpha is {corner_alpha}, expected < 128")

# Check BuildCity.cs draws SplashImage ?? MapImage, not the sheet cell
buildcity_text = BUILDCITY.read_text()
if "SplashImage ?? foundedCityImage.MapImage" not in buildcity_text:
    failures.append("BuildCity.cs does not draw SplashImage ?? MapImage")

# Check CityImage has SplashImage field
cityimage = REPO / "Model" / "ImageSets" / "CityImage.cs"
if "public IImageSource? SplashImage" not in cityimage.read_text():
    failures.append("CityImage.cs missing SplashImage field")

# Check CityLoader sets SplashImage
cityloader = REPO / "UI.Classic" / "ImageLoader" / "CityLoader.cs"
if "SplashImage = active.GetFossArtCitySplash" not in cityloader.read_text():
    failures.append("CityLoader.cs does not set SplashImage")

if failures:
    print("FAILURES:")
    for f in failures:
        print(f"  - {f}")
    sys.exit(1)

print("founding-city splash fix verified: 48 crisp 900x900 RGBA splashes ship, BuildCity draws them")
sys.exit(0)