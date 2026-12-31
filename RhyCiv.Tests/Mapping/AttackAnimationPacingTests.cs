using System.Text.RegularExpressions;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// crhy/rhYciv#89: "The attack animation needs work. It needs to be smoother, and
/// last a little longer."
/// <para>
/// The attack view's pacing is three plain constants in
/// RaylibUI/RunGame/GameControls/Mapping/Views/AttackAnimation.cs: the redraw
/// interval handed to BaseGameView, the number of aftermath frames held when a
/// unit falls, and the step through the combat rounds that drive the exchange.
/// The view draws with raylib natives and cannot be instantiated in the test
/// runner, so the pacing contract is pinned here against the source the same way
/// the view-piece marker art is pinned in ViewPieceCursorTests.
/// </para>
/// <para>
/// "Smoother" is the redraw interval and the exchange step: the health bars must
/// move one combat round at a time, not every second round, so the exchange reads
/// finer. "Longer" is the held aftermath and the number of real rounds shown: a
/// representative battle must last at least as long as the pre-#89 animation.
/// </para>
/// </summary>
public class AttackAnimationPacingTests
{
    // The classic battle-art set carries eight explosion frames (battleAnim in
    // UI.Compact/CompactInterface.cs and UI.CompatAlternate), the number the
    // exchange phase scales with.
    private const int BattleTextures = 8;

    // A ten-round exchange: a strong unit against a defended one, the kind of
    // fight the issue's "last a little longer" is about.
    private const int SampleRounds = 10;

    // The pre-#89 animation at these numbers: 70ms redraw, 12 aftermath frames,
    // every 5th round shown. Explosion ceil(10/5) x 8 x 70 = 1120ms, aftermath
    // 12 x 70 = 840ms, total 1960ms. The new pacing must not fall below it.
    private const int BaselineTotalMs = 1960;

    [Fact]
    public void RedrawIntervalIsFineEnoughToReadAsSmooth()
    {
        var interval = ReadIntervalMs();

        // f234 set the ceiling at 55ms (down from 70). The exchange must not be
        // played back slower than that, or the explosion reads as a slideshow.
        Assert.True(interval <= 55, $"redraw interval is {interval}ms, above the 55ms smoothness ceiling");
        Assert.True(interval > 0, $"redraw interval is {interval}ms");
    }

    [Fact]
    public void ExchangeStepsThroughEveryCombatRound()
    {
        var step = ReadRoundStep();

        // Every round drives the exchange, so the health bars move one round at a
        // time and the battle textures play round after round with no gap. A step
        // of 2 (f234) skips rounds and makes the health bar jump.
        Assert.Equal(1, step);
    }

    [Fact]
    public void AftermathIsHeldForOverASecond()
    {
        var interval = ReadIntervalMs();
        var aftermathFrames = ReadAftermathFrames();

        // The pause after a kill has to be long enough to see who was left
        // standing: at least a little over a second at the view's own interval.
        Assert.True(aftermathFrames * interval >= 1200,
            $"aftermath is held {aftermathFrames} x {interval} = {aftermathFrames * interval}ms, under 1200ms");
    }

    [Fact]
    public void RepresentativeBattleLastsAtLeastAsLongAsBeforeTheFix()
    {
        var interval = ReadIntervalMs();
        var step = ReadRoundStep();
        var aftermathFrames = ReadAftermathFrames();

        // The same arithmetic AttackAnimation runs: shown rounds x battle textures
        // frames for the exchange, plus the held aftermath, all at the interval.
        var shownRounds = (int)Math.Ceiling(SampleRounds / (double)step);
        var exchangeMs = shownRounds * BattleTextures * interval;
        var totalMs = exchangeMs + aftermathFrames * interval;

        Assert.True(totalMs >= BaselineTotalMs,
            $"a {SampleRounds}-round battle now lasts {totalMs}ms, below the {BaselineTotalMs}ms baseline");
    }

    private static int ReadIntervalMs()
    {
        var source = ReadSource();
        // The interval is the literal after the isDefault flag in the base call:
        //     ... forceRedraw) : base(..., false, 45, args.Location...)
        var match = Regex.Match(source, @"false,\s*(\d+),");
        Assert.True(match.Success, "could not find the redraw interval in AttackAnimation.cs");
        return int.Parse(match.Groups[1].Value);
    }

    private static int ReadAftermathFrames()
    {
        var source = ReadSource();
        var match = Regex.Match(source, @"AftermathFrames\s*=\s*(\d+)");
        Assert.True(match.Success, "could not find AftermathFrames in AttackAnimation.cs");
        return int.Parse(match.Groups[1].Value);
    }

    private static int ReadRoundStep()
    {
        var source = ReadSource();
        var match = Regex.Match(source, @"explosion\s*\+=\s*(\d+)");
        Assert.True(match.Success, "could not find the exchange round step in AttackAnimation.cs");
        return int.Parse(match.Groups[1].Value);
    }

    private static string ReadSource()
    {
        var path = Path.Combine(FindRepositoryRoot(), "RaylibUI", "RunGame", "GameControls",
            "Mapping", "Views", "AttackAnimation.cs");
        Assert.True(File.Exists(path), $"missing attack animation source: {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}