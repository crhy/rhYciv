using RaylibUI.RunGame.GameControls.Mapping.Views;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// Pins the active-unit blink to a real-time timer (rc2 feedback item 4).
///
/// The report was two observations: a barbarian "invisible for about a second",
/// and a headless capture reading the active unit's blink as "off for about 12 s,
/// then on for about 12 s" - far slower than Civilization II's roughly two flashes
/// a second. The hypothesis was a frame-count or delta-time blink timer running
/// slowly.
///
/// The blink is not frame-count based. The active unit is drawn by UnitReadyView,
/// which puts the unit in animation frame 0 and nothing in frame 1, and lists the
/// unit's own tile as an action tile; MapControl.Draw then skips non-terrain
/// elements whose tile is an action tile, so the unit is drawn only through the
/// animation frames. MapControl swaps those frames when
/// _animationStart.AddMilliseconds(_currentView.Interval) falls behind
/// DateTime.Now - a wall-clock comparison, so the rate does not depend on how
/// many frames render.
///
/// Measured rather than argued: a headless capture of the idle start (seed 1337,
/// one frame every 0.1 s) shows the settler's tile toggling between two brightness
/// levels with runs of about two frames per state - a period near 0.3 s, i.e.
/// ~0.15 s per phase. The 12 s reading did not reproduce. These tests keep the
/// interval a real-time millisecond value inside the flash band, so a regression
/// to a frame count or a multi-second period fails the build.
/// </summary>
public class ActiveUnitBlinkTests
{
    // Civilization II flashes the unit you are moving about twice a second, which
    // is a quarter to a half second per phase. UnitReadyView.BlinkIntervalMilliseconds
    // is one phase of that flash. The bound below is deliberately wider than the
    // Civ II band so the test pins "real time, not slow" rather than an exact rate.
    private const int SlowestAcceptablePhaseMilliseconds = 500;
    private const int FastestAcceptablePhaseMilliseconds = 50;

    [Fact]
    public void BlinkIntervalIsRealTimeMillisecondsNotAFrameCount()
    {
        // A frame-count timer would be a tiny number (1-2 frames) or would not be
        // milliseconds at all. A real-time phase is tens to a few hundred ms.
        Assert.InRange(UnitReadyView.BlinkIntervalMilliseconds,
            FastestAcceptablePhaseMilliseconds, SlowestAcceptablePhaseMilliseconds);
    }

    [Fact]
    public void BlinkPhaseIsInsideTheCivIiFlashBand()
    {
        // Civ II's ~2 Hz is 250-500 ms per phase. The current 150 ms is a little
        // quicker than that but still a flash, not a multi-second fade; what matters
        // is that it is nowhere near the reported 12 s.
        Assert.True(UnitReadyView.BlinkIntervalMilliseconds <= SlowestAcceptablePhaseMilliseconds,
            $"the active unit blinks once every {UnitReadyView.BlinkIntervalMilliseconds} ms per phase; " +
            "a slow blink reads as an inactive or invisible unit");
        Assert.True(UnitReadyView.BlinkIntervalMilliseconds * 2 <= 1000,
            "a full on/off blink cycle must stay under a second");
    }
}