using RhyCiv.Engine.Units;
using Model.Core.Units;
using RaylibUI.RunGame.GameControls.Mapping.Views.ViewElements;

namespace RaylibUI.RunGame.GameControls.Mapping.Views;

public class UnitReadyView : BaseGameView
{
    /// <summary>
    /// How long one blink phase lasts, in milliseconds of real time. The active
    /// unit is drawn in frame 0 and left out of frame 1, and MapControl swaps the
    /// two every this many milliseconds against <c>DateTime.Now</c> - a wall-clock
    /// timer, not a frame count, so the flash keeps its rate however slow or fast
    /// the frames run. Civilization II flashes the unit you are moving about twice
    /// a second; this keeps each phase inside that band. rc2 feedback reported the
    /// blink as "off for about 12 s, then on for about 12 s" and an inactive unit
    /// as invisible; a headless capture of the idle start measured the toggle at
    /// roughly 0.15 s per phase, so the timer was already real time and the report
    /// did not reproduce here. The constant is pinned by ActiveUnitBlinkTests so a
    /// change to a frame count or a multi-second period fails the build.
    /// </summary>
    public const int BlinkIntervalMilliseconds = 150;

    public UnitReadyView(GameScreen gameScreen, IGameView? currentView, int viewHeight,
        int viewWidth, Unit unit, bool forceRedraw, System.Numerics.Vector2? offsets = null)
        : base(gameScreen, unit.CurrentLocation,
        currentView, viewHeight, viewWidth, true, BlinkIntervalMilliseconds, new []{ unit.CurrentLocation }, forceRedraw, offsets)
    {
        this.Unit = unit;
        var activeInterface = gameScreen.Main.ActiveInterface;

        var elements = new List<IViewElement>();
        ImageUtils.GetUnitTextures(unit, activeInterface, gameScreen.Game, elements, ActivePos with{ Y = ActivePos.Y + Dimensions.TileHeight - activeInterface.UnitImages.UnitRectangle.Height.ZoomScale(gameScreen.Zoom)}, useMapArt: true);

        SetAnimation(elements);

        SetAnimation([]);
    }

    public Unit Unit { get; set; }
}