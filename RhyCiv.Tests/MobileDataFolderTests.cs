using RhyCiv.Engine;

namespace RhyCiv.Tests;

/// <summary>
/// The Android and iOS ports unpack the bundled game data into the app's data
/// directory and point the engine at it with RHYCIV_DATA_DIR (crhy/rhYciv#116).
/// These tests pin that contract: the data directory is searched first, and it
/// is where settings and saves live.
/// </summary>
public class MobileDataFolderTests
{
    private const string DataDir = "/data/data/io.github.crhy.rhyciv/files/rhyciv";

    [Fact]
    public void BuiltInSearchPathsStartWithTheDataDirOverride()
    {
        var original = Environment.GetEnvironmentVariable("RHYCIV_DATA_DIR");
        try
        {
            Environment.SetEnvironmentVariable("RHYCIV_DATA_DIR", DataDir);
            Assert.Equal(DataDir, Settings.BuiltInSearchPaths[0]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("RHYCIV_DATA_DIR", original);
        }
    }

    [Fact]
    public void BuiltInSearchPathsFallBackToTheExecutableDirectory()
    {
        var original = Environment.GetEnvironmentVariable("RHYCIV_DATA_DIR");
        try
        {
            Environment.SetEnvironmentVariable("RHYCIV_DATA_DIR", null);
            Assert.DoesNotContain(DataDir, Settings.BuiltInSearchPaths);
        }
        finally
        {
            Environment.SetEnvironmentVariable("RHYCIV_DATA_DIR", original);
        }
    }

    [Fact]
    public void LocalAppDataFolderIsTheDataDirOverride()
    {
        var original = Environment.GetEnvironmentVariable("RHYCIV_DATA_DIR");
        try
        {
            Environment.SetEnvironmentVariable("RHYCIV_DATA_DIR", DataDir);
            Assert.Equal(DataDir, Settings.GetLocalAppDataFolder());
        }
        finally
        {
            Environment.SetEnvironmentVariable("RHYCIV_DATA_DIR", original);
        }
    }
}