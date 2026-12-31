using System.IO.Compression;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// Pins the cursor cell of the generated icon sheet (crhy/rhYciv#44, "Cursor looks
/// retarded"). CompatAlternateInterface draws the active-unit marker from
/// ICONS.png's 64x32 cell at (199, 256):
///     PicSources.Add("viewPiece", [new BitmapStorage("ICONS", new Rectangle(199, 256, 64, 32), true)]);
/// Before a259ead0 the diamond was drawn straight onto the sheet's own opaque grey
/// background, so the cell came out as a grey box over the map with the diamond
/// inside it. build_icons() now pastes the marker onto a transparent scratch tile
/// first, so the cell keeps real alpha: transparent corners around the diamond,
/// an opaque white outline, and a semi-transparent dark fill that lets the terrain
/// show through. ViewPieceCursorTests pins the separate 300x150 VIEWPIECE.png art
/// and WaitingView's render-scale maths; these tests pin the sheet cell itself.
/// </summary>
public class IconsCursorCellTests
{
    // CompatAlternateInterface.cs:233 reads the marker from this exact cell of
    // the sheet; scripts/build_standalone_sheets.py build_icons() pastes the
    // marker at (199, 256). The cell location is the contract both sides rest
    // on; change one and these tests fail by design.
    private const int CellX = 199;
    private const int CellY = 256;
    private const int CellWidth = 64;
    private const int CellHeight = 32;

    [Fact]
    public void IconsCursorCellCornersAreFullyTransparent()
    {
        var (width, height, rgba) = ReadIcons();

        // The grey box of #44: the cell used to carry the sheet's opaque grey
        // background in every corner. The generator keeps the corners clear now,
        // so only the diamond ever covers the terrain.
        foreach (var (x, y) in new[]
        {
            (CellX, CellY), (CellX + CellWidth - 1, CellY),
            (CellX, CellY + CellHeight - 1), (CellX + CellWidth - 1, CellY + CellHeight - 1)
        })
        {
            Assert.True(rgba[(y * width + x) * 4 + 3] == 0,
                $"ICONS cursor cell corner ({x}, {y}) is not transparent: alpha " +
                $"{rgba[(y * width + x) * 4 + 3]}");
        }
    }

    [Fact]
    public void IconsCursorDiamondOutlineIsOpaqueWhiteAtEveryVertex()
    {
        var (width, height, rgba) = ReadIcons();

        // build_icons() pastes the marker with an opaque white outline
        // (245, 245, 245, 255). Blank art would read as "transparent, good"
        // above while drawing nothing at all, so every vertex of the diamond
        // (left, top, right, bottom in cell coordinates) has an opaque pixel.
        foreach (var (vx, vy) in new[]
        {
            (CellX, CellY + CellHeight / 2), (CellX + CellWidth / 2, CellY),
            (CellX + CellWidth - 1, CellY + CellHeight / 2), (CellX + CellWidth / 2, CellY + CellHeight - 1)
        })
        {
            var opaqueWhite = 0;
            for (var x = Math.Max(0, vx - 2); x < Math.Min(width, vx + 3); x++)
            {
                for (var y = Math.Max(0, vy - 2); y < Math.Min(height, vy + 3); y++)
                {
                    var at = (y * width + x) * 4;
                    if (rgba[at + 3] == 255 && rgba[at] == 245 && rgba[at + 1] == 245 && rgba[at + 2] == 245)
                    {
                        opaqueWhite++;
                    }
                }
            }

            Assert.True(opaqueWhite > 0, $"no opaque white outline pixel near diamond vertex ({vx}, {vy})");
        }
    }

    [Fact]
    public void IconsCursorDiamondFillIsSemiTransparentDark()
    {
        var (width, _, rgba) = ReadIcons();

        // The diamond interior is a soft dark backing (40, 55, 70, 90) - opaque
        // enough to hold the outline against pale terrain, transparent enough to
        // let the tile underneath show through.
        var at = ((CellY + CellHeight / 2) * width + CellX + CellWidth / 2) * 4;
        Assert.Equal(40, rgba[at]);
        Assert.Equal(55, rgba[at + 1]);
        Assert.Equal(70, rgba[at + 2]);
        Assert.Equal(90, rgba[at + 3]);
    }

    private static (int Width, int Height, byte[] Rgba) ReadIcons()
    {
        var path = Path.Combine(FindRepositoryRoot(), "RaylibUI", "FOSSart", "Standalone", "ICONS.png");
        Assert.True(File.Exists(path), $"missing icon sheet: {path}");
        return DecodeRgba8Png(path);
    }

    /// <summary>
    /// Un-filtered RGBA8 pixels of a non-interlaced PNG, top row first, four
    /// bytes per pixel (R, G, B, A). Same hand-decoded PNG as
    /// ViewPieceCursorTests: keeps the alpha checks free of native (raylib) and
    /// third-party dependencies in the test project.
    /// </summary>
    private static (int Width, int Height, byte[] Rgba) DecodeRgba8Png(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
            bytes.Take(8).ToArray());

        static int BeInt(byte[] data, int at) =>
            (data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3];

        var idat = new MemoryStream();
        int width = 0, height = 0;
        var pos = 8;
        while (pos + 8 <= bytes.Length)
        {
            var length = BeInt(bytes, pos);
            var type = System.Text.Encoding.ASCII.GetString(bytes, pos + 4, 4);
            if (type == "IHDR")
            {
                width = BeInt(bytes, pos + 8);
                height = BeInt(bytes, pos + 12);
                Assert.Equal(8, bytes[pos + 16]);            // bit depth
                Assert.Equal(6, bytes[pos + 17]);            // colour type 6 = RGBA
                Assert.Equal(0, bytes[pos + 18]);            // deflate compression
                Assert.Equal(0, bytes[pos + 19]);            // adaptive filtering
                Assert.Equal(0, bytes[pos + 20]);            // non-interlaced
            }
            else if (type == "IDAT")
            {
                idat.Write(bytes, pos + 8, length);
            }

            pos += 12 + length; // data, then a CRC
            if (type == "IEND")
            {
                break;
            }
        }

        Assert.True(width > 0 && height > 0, $"{Path.GetFileName(path)} has no IHDR");

        var idatBytes = idat.ToArray();
        var raw = new byte[(width * 4 + 1) * height];
        using (var compressed = new MemoryStream(idatBytes, 2, idatBytes.Length - 2))
        using (var deflate = new DeflateStream(compressed, CompressionMode.Decompress))
        {
            var filled = 0;
            while (filled < raw.Length)
            {
                var read = deflate.Read(raw, filled, raw.Length - filled);
                if (read == 0)
                {
                    break;
                }

                filled += read;
            }

            Assert.Equal(raw.Length, filled);
        }

        static int Paeth(int a, int b, int c)
        {
            var p = a + b - c;
            var pa = Math.Abs(p - a);
            var pb = Math.Abs(p - b);
            var pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        var stride = width * 4;
        var rgba = new byte[stride * height];
        var at = 0;
        for (var y = 0; y < height; y++)
        {
            var filter = raw[at++];
            for (var x = 0; x < stride; x++)
            {
                var cur = raw[at++];
                byte left = x >= 4 ? rgba[y * stride + x - 4] : (byte)0;
                byte up = y > 0 ? rgba[(y - 1) * stride + x] : (byte)0;
                byte upLeft = x >= 4 && y > 0 ? rgba[(y - 1) * stride + x - 4] : (byte)0;
                rgba[y * stride + x] = filter switch
                {
                    0 => cur,
                    1 => (byte)(cur + left),
                    2 => (byte)(cur + up),
                    3 => (byte)(cur + (left + up) / 2),
                    4 => (byte)(cur + Paeth(left, up, upLeft)),
                    _ => throw new InvalidDataException($"{Path.GetFileName(path)} uses filter {filter}")
                };
            }
        }

        return (width, height, rgba);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}