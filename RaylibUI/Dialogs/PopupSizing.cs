namespace RaylibUI;

/// <summary>
/// The sizing arithmetic dialogs and popups are laid out with, as pure
/// numbers -- no window, no controls, no display -- so the bounds can be
/// pinned by tests at any screen size.
/// <para>
/// Windows used to open huge on high-resolution screens: a popup scaled with
/// the window instead of its content, and a picture the dialog had no bound
/// on dragging the window off the screen entirely (rq02, 0.2.4 rc1 feedback).
/// These are the bounds every popup is laid out against: a popup is sized to
/// its content, and never past a sensible fraction of the screen it is on.
/// </para>
/// </summary>
public static class PopupSizing
{
    /// <summary>
    /// The largest fraction of the screen a popup may occupy -- across, and
    /// down. A message that needs more room scrolls inside its panel rather
    /// than stretching the window to the size of the screen.
    /// </summary>
    public const float MaxWidthFraction = 0.60f;
    public const float MaxHeightFraction = 0.70f;

    /// <summary>The widest a popup may be on a screen this wide (logical pixels).</summary>
    public static int MaxWidth(int screenWidth) => Math.Max(1, (int)(screenWidth * MaxWidthFraction));

    /// <summary>The tallest a popup may be on a screen this tall (logical pixels).</summary>
    public static int MaxHeight(int screenHeight) => Math.Max(1, (int)(screenHeight * MaxHeightFraction));

    /// <summary>
    /// The scale at which a picture of <paramref name="rawWidth"/> x
    /// <paramref name="rawHeight"/> fits a slot without being enlarged: the
    /// smaller of the two fractions, kept within [0.01, 1]. A picture that
    /// already fits comes back at 1, so the caller never scales one up.
    /// </summary>
    public static float FitScale(int rawWidth, int rawHeight, int slotWidth, int slotHeight)
    {
        if (rawWidth <= 0 || rawHeight <= 0 || slotWidth <= 0 || slotHeight <= 0)
        {
            return 1f;
        }

        var scale = Math.Min(slotWidth / (float)rawWidth, slotHeight / (float)rawHeight);
        // The division rounds up, so the scaled picture can exceed the slot
        // by a rounding ulp; nudge down so it fits for real.
        if (rawWidth * scale > slotWidth || rawHeight * scale > slotHeight)
        {
            scale *= 0.999999f;
        }

        return Math.Clamp(scale, 0.01f, 1f);
    }
}