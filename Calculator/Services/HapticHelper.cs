using Microsoft.Maui.Devices;

namespace Calculator.Services;

/// <summary>
/// Tiny helper for short touch feedback on button presses.
/// Prefers a short device vibration (the literal "vibration" feedback); if the
/// platform can't vibrate, falls back to a haptic "click" tap. Both guards make it
/// safe on every platform and in the designer (where neither is available).
/// </summary>
public static class HapticHelper
{
    private static readonly TimeSpan TapDuration = TimeSpan.FromMilliseconds(25);

    /// <summary>Fire a short touch feedback. Safe to call from the UI thread on any button tap.</summary>
    public static void Tap()
    {
        try
        {
            // Prefer an actual vibration (explicit request).
            if (Vibration.Default.IsSupported)
            {
                Vibration.Default.Vibrate(TapDuration);
                return;
            }
        }
        catch
        {
            // Fall through to haptic feedback on any platform error.
        }

        try
        {
            if (HapticFeedback.Default.IsSupported)
                HapticFeedback.Default.Perform(HapticFeedbackType.Click);
        }
        catch
        {
            // Best-effort: if even haptics are unavailable, silently do nothing.
        }
    }
}
