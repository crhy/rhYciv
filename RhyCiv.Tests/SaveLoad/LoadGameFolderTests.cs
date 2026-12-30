using System.Text.RegularExpressions;
using RhyCiv.Engine;
using RhyCiv.UI.Classic.Dialogs.FileDialogs;
using Model.InterfaceActions;

namespace RhyCiv.Tests.SaveLoad;

/// <summary>
/// Load Game has to open the folder the saves are in, from every entry point.
/// <para>
/// rhY reported that Load Game opened the wrong folder on rc2: the saves live
/// in <see cref="Settings.SaveGameFolder"/> (ApplicationDataFolder/Saves), but
/// the file dialog can fall back to <see cref="Settings.GameDataPath"/> -- the
/// Civ 2 data folder -- which does not hold them. Both Load Game entry points
/// (the main menu's "Load game" and the in-game Game &gt; Load) are pinned here:
/// the main menu through the handler that builds the file action the dialog is
/// handed, and the in-game command through its source, since the command can
/// only be run from a live game screen.
/// </para>
/// </summary>
public class LoadGameFolderTests : IDisposable
{
    private readonly string _folder;

    public LoadGameFolderTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "rhyciv-loadgame-folder-" + Guid.NewGuid().ToString("N"));
        Settings.DataFolder = () => _folder;
    }

    public void Dispose()
    {
        Settings.DataFolder = () => Path.Combine(Path.GetTempPath(), "rhyciv-tests-unset");
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void MainMenuLoadGameOpensTheSavesFolder()
    {
        // The main menu's "Load game" is answered by the LoadGame handler, whose
        // Show() builds the FileAction the main menu hands to the file dialog.
        // The dialog opens the action's initial directory, so that is what the
        // player sees -- it must be the folder the saves are in.
        var action = new LoadGame().Show(null!);

        var fileAction = Assert.IsType<FileAction>(action);
        Assert.Equal(Settings.SaveGameFolder, fileAction.FileInfo.InitialDirectory);

        // The dialog must also offer the saves it finds there: autosaves and
        // loaded games are .sav files, and the filter is what the dialog shows.
        Assert.NotEmpty(fileAction.FileInfo.Filters);
        Assert.All(fileAction.FileInfo.Filters, filter =>
            Assert.True(filter.IsMatch("autosave1.sav"), "the load filter hides .sav saves"));
    }

    [Fact]
    public void InGameLoadOpensTheSavesFolder()
    {
        // Game > Load builds its file dialog directly, away from the main menu's
        // handler; it has to name the saves folder itself. Only a live game screen
        // can run the command, so its wiring is pinned at the source, the way the
        // menu entries are pinned in MenuEntriesDoSomethingTests.
        var source = File.ReadAllText(Path.Combine(RepositoryRoot(),
            "RaylibUI", "RunGame", "Commands", "LoadGame.cs"));

        Assert.Matches(@"new FileDialog\([\s\S]*?Settings\.SaveGameFolder", source);
        Assert.DoesNotMatch(@"new FileDialog\([\s\S]*?Settings\.GameDataPath", source);
    }

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}