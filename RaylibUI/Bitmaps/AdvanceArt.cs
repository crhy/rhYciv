using Model.Core.Advances;
using Model.Images;
using System.Text.RegularExpressions;

namespace RaylibUI;

/// <summary>
/// An advance's own picture, fetched by name from the bundled art set.
/// <para>
/// The research list wore one badge per knowledge category: four pictures for
/// eighty-eight advances, so Bronze Working, Masonry and Pottery all carried the
/// same gear and Horseback Riding and Warrior Code the same banner (#rq07 item 5).
/// The set already holds a 36x20 picture named for each advance -- the size the
/// civilopedia draws them at -- so the list asks for that one, and falls back to
/// the category badge only for an advance that has no picture of its own.
/// </para>
/// </summary>
public static class AdvanceArt
{
    /// <summary>Where an advance's own picture is kept, under the art set's root.</summary>
    public const string PictureDirectory = "Icons/Advances";

    private const string CategoryDirectory = "Icons/AdvanceCategories";

    private static readonly string[] CategoryArt = ["academic", "applied", "military", "social"];

    /// <summary>
    /// The pictures are named for the advance with everything but letters and
    /// digits removed. Four names in the shipped rules do not follow that rule,
    /// and are listed here rather than guessed at.
    /// </summary>
    private static readonly Dictionary<string, string> Exceptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Superconductors"] = "superconductor",
        ["The Corporation"] = "corporation",
        ["The Republic"] = "republic",
        ["The Wheel"] = "wheel"
    };

    /// <summary>
    /// The file name an advance's picture is stored under, without its extension,
    /// or null when the name reduces to nothing.
    /// </summary>
    public static string? FileName(Advance advance)
    {
        if (Exceptions.TryGetValue(advance.Name, out var named))
        {
            return named;
        }

        var name = Regex.Replace(advance.Name, "[^A-Za-z0-9]", string.Empty);
        return name.Length == 0 ? null : name.ToLowerInvariant();
    }

    /// <summary>
    /// The picture to draw beside an advance: its own where the set has one, and
    /// the badge for its category where it does not.
    /// </summary>
    public static IImageSource Source(Advance advance)
    {
        var name = FileName(advance);
        if (name != null && FossArt.GetSource(Path.Combine(PictureDirectory, $"{name}.png")) is { } source)
        {
            return source;
        }

        var category = advance.KnowledgeCategory;
        if (category < 0 || category >= CategoryArt.Length)
        {
            category = 1;
        }

        return new BitmapStorage(Path.Combine(CategoryDirectory, $"{CategoryArt[category]}.png"));
    }
}