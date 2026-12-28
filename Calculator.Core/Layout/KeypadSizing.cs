namespace Calculator.Core.Layout;

/// <summary>
/// Shares the height of the window between the display and the keypad. The keys have a size they
/// look best at and the display gets the rest, but on a 640 dp phone, with a large system font, or
/// in split screen there is no rest: the expression was laid out with a height of 0.
/// </summary>
public static class KeypadSizing
{
    /// <summary>The keys start to shrink when the display would become lower than this: one line and its result.</summary>
    public const double ComfortableDisplay = 132;

    /// <summary>Below this the display cannot be read. The keypad gives way, and scrolls.</summary>
    public const double SmallestDisplay = 90;

    /// <summary>Smaller keys could not be hit any more.</summary>
    public const double SmallestScale = 0.6;

    /// <param name="available">Height left for the display and the keypad together.</param>
    /// <param name="keys">Height of all rows of keys at full size.</param>
    /// <param name="spacing">Height of the gaps and captions between them, which keep their size.</param>
    /// <returns>The factor for the height of the keys, and the height the keypad may take up.</returns>
    public static (double Scale, double KeypadHeight) Fit(double available, double keys, double spacing)
    {
        double scale = Math.Clamp((available - ComfortableDisplay - spacing) / keys, SmallestScale, 1);
        double height = spacing + scale * keys;
        return (scale, Math.Max(0, Math.Min(height, available - SmallestDisplay)));
    }

    /// <summary>The height of the result line in a display of the given inner height.</summary>
    public static double ResultHeight(double display) => Math.Clamp(display * 0.55, 0, 88);
}
