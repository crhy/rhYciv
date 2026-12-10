using System;
using System.Numerics;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using Model;
using Model.Core.GameRules;
using Model.Images;
using Model.ImageSets;
using Raylib_CSharp.Transformations;
using RaylibUtils;

namespace RhyCiv.UI.Classic.ImageLoader
{
    public static class UnitLoader
    {
        private const int UnitColumns = 9;
        private const int OriginalUnitWidth = 64;
        private const int ShieldWidth = 12;

        public static void LoadUnits(Ruleset ruleset, ClassicInterface active)
        {
            var logicalSize = new Vector2(OriginalUnitWidth, active.UnitsPxHeight);

            // Initialize objects
            var units = new UnitImage[UnitColumns * active.UnitsRows];

            for (var i = 0; i < units.Length; i++)
            {
                var originalSource = GetClassicUnitImage(active, i);
                var mapSource = active.GetFossArtUnitImage(i) ?? originalSource;

                // Keep the classic 64px unit sheet as the UI icon source. City
                // windows, status panels, listboxes and production pickers all
                // expect small Civ2 sprites. The high-resolution FOSS art belongs
                // only to zoomable map rendering.
                var uiProps = Images.ExtractBitmapData(originalSource, active);

                // The sheet is cut for seven 48px rows; the alternate interface
                // asks for nine 64px rows from it, so every cell past the fourth
                // row is clipped or falls off the sheet and extracts short or
                // empty - a sliver of a sprite, which reads as missing art. When
                // the classic cell cannot deliver a full icon, use the
                // high-resolution art instead: every real unit type ships one.
                IImageSource image = originalSource;
                if (!ReferenceEquals(mapSource, originalSource) &&
                    (uiProps.Image.Width < OriginalUnitWidth || uiProps.Image.Height < active.UnitsPxHeight))
                {
                    image = mapSource;
                }

                units[i] = new UnitImage
                {
                    Image = image,
                    MapImage = ReferenceEquals(mapSource, originalSource) ? null : mapSource,
                    FlagLoc = uiProps.Flag1,
                    LogicalSize = logicalSize,
                };
            }

            active.UnitImages.UnitRectangle = new Rectangle(0, 0, logicalSize.X, logicalSize.Y);
            active.UnitImages.Units = units;

            active.GetShieldImages();
        }

        private static IImageSource GetClassicUnitImage(ClassicInterface active, int index)
        {
            if (active.PicSources.TryGetValue("unit", out var unitIcons) &&
                index >= 0 && index < unitIcons.Length &&
                unitIcons[index] is BitmapStorage bitmap &&
                string.Equals(Path.GetFileNameWithoutExtension(bitmap.Filename), "UNITS", StringComparison.OrdinalIgnoreCase))
            {
                return unitIcons[index];
            }

            return new BitmapStorage("UNITS",
                new Rectangle(1 + 65 * (index % UnitColumns), 1 + (active.UnitsPxHeight + 1) * (index / UnitColumns),
                    OriginalUnitWidth, active.UnitsPxHeight),
                searchFlagLoc: true);
        }
    }
}
