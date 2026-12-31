using RhyCiv.Engine;

namespace RhyCiv.Tests.IO;

/// <summary>
/// Issue #62 asks for one game on Android, iOS, Windows and macOS. Saves, logs and
/// settings live under the platform's per-user data folder, and that lookup only
/// knew the three desktop ones: on Android and iOS it threw
/// NotImplementedException("Unknown OS Platform") on the first launch, before a save
/// could be written at all. These rows are walked with the platform, the environment
/// and the sandbox folder passed in, so all five targets are checked on one machine.
/// </summary>
public class PlatformDataFolderTests
{
    private static string Resolve(Settings.DataPlatform platform, params (string Key, string Value)[] environment)
    {
        var values = environment.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal);
        return Settings.GetLocalAppDataFolder(platform, values.GetValueOrDefault, "/data/user/0/io.github.crhy.rhyciv/files");
    }

    [Fact]
    public void WindowsSavesGoToTheLocalAppDataFolder()
    {
        Assert.Equal("/windows/appdata",
            Resolve(Settings.DataPlatform.Windows, ("LOCALAPPDATA", "/windows/appdata")));
    }

    [Fact]
    public void LinuxSavesGoToXdgDataHomeAndFallBackToTheHomeDirectory()
    {
        Assert.Equal("/xdg", Resolve(Settings.DataPlatform.Linux, ("XDG_DATA_HOME", "/xdg")));
        Assert.Equal("/home/rhy/.local/share", Resolve(Settings.DataPlatform.Linux, ("HOME", "/home/rhy")));
    }

    [Fact]
    public void MacSavesGoToTheApplicationSupportFolder()
    {
        Assert.Equal("/home/rhy/Library/Application Support",
            Resolve(Settings.DataPlatform.Mac, ("HOME", "/home/rhy")));
    }

    [Fact]
    public void AndroidSavesGoToTheAppsOwnSandboxFolder()
    {
        Assert.Equal("/data/user/0/io.github.crhy.rhyciv/files", Resolve(Settings.DataPlatform.Android));
    }

    [Fact]
    public void IosSavesGoToTheAppsOwnSandboxFolder()
    {
        Assert.Equal("/data/user/0/io.github.crhy.rhyciv/files", Resolve(Settings.DataPlatform.iOS));
    }

    [Fact]
    public void TheDataDirectoryOverrideIsUsedOnEveryPlatform()
    {
        foreach (var platform in new[] { Settings.DataPlatform.Windows, Settings.DataPlatform.Linux, Settings.DataPlatform.Mac,
                                         Settings.DataPlatform.Android, Settings.DataPlatform.iOS })
        {
            Assert.Equal("/extracted/rhyciv",
                Resolve(platform, ("RHYCIV_DATA_DIR", "/extracted/rhyciv")));
        }
    }
}