using Microsoft.Maui.Devices;

namespace Calculator.Services;

/// <summary>
/// Tiny helper for short touch feedback on button presses.
/// <para>
/// On Android a short explicit vibration is exactly right, and the duration is honoured.
/// On Apple platforms it is not: Vibration.IsSupported is hardcoded true, the duration is
/// discarded, and every keypress fires the ~500 ms system alert buzz on an iPhone and nothing at
/// all on an iPad or a Mac — so there the haptic "click" is tried first. Both calls are guarded,
/// which also keeps the designer (where neither service exists) happy.
/// </para>
/// </summary>
public static class HapticHelper
{
    private static readonly TimeSpan TapDuration = TimeSpan.FromMilliseconds(25);

    /// <summary>Fire a short touch feedback. Safe to call from the UI thread on any button tap.</summary>
    public static void Tap()
    {
#if IOS || MACCATALYST
        if (TryHaptic()) return;
        TryVibrate();
#else
        if (TryVibrate()) return;
        TryHaptic();
#endif
    }

    private static bool TryVibrate()
    {
        try
        {
            if (!Vibration.Default.IsSupported) return false;
            Vibration.Default.Vibrate(TapDuration);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryHaptic()
    {
        try
        {
            if (!HapticFeedback.Default.IsSupported) return false;
            HapticFeedback.Default.Perform(HapticFeedbackType.Click);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
