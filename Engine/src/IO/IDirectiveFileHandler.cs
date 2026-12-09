namespace RhyCiv.Engine;

/// <summary>
/// Opt-in bare <c>@NAME</c> lines that belong to the section they sit in rather
/// than starting a new one.
/// <para>
/// <see cref="TextFileParser"/> opens a new section at every bare <c>@NAME</c>
/// line. A file format that also uses bare <c>@NAME</c> lines as properties of
/// the section around them -- Game.txt's <c>@options</c> and
/// <c>@checkbox</c>, which say what the lines below them are -- implements this
/// interface and names them here; those lines are then passed to
/// <see cref="IFileHandler.ProcessSection"/> as content instead of cutting the
/// section off before them. Read as section headers they drop the section's
/// choices: a dialog asked for its options got none, and the answers built on
/// them never ran.
/// </para>
/// </summary>
public interface IDirectiveFileHandler
{
    /// <summary>
    /// Bare <c>@NAME</c> lines (without the <c>@</c>) that are content of the
    /// current section, not the start of a new one. Compared exactly, as written
    /// in the file.
    /// </summary>
    IReadOnlySet<string> DirectiveNames { get; }
}