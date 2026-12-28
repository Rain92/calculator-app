using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using AndroidX.Core.View;

namespace Calculator;

// Portrait only. The keypad is 6 columns by 8 rows of keys; MainPage shrinks them for a low window
// and lets them scroll as a last resort, but in landscape on a phone that is no way to calculate.
// ConfigChanges.Orientation stays declared so that a rotation the system forces anyway (Android 16
// ignores this lock on large screens) is handled in place rather than by recreating the Activity.
// The same goes for a keyboard being connected or folded out.
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density |
                           ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection |
                           ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        UseLightNavigationIcons();
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        UseLightNavigationIcons();   // switching the system theme resets them
    }

    // The counterpart of Window.StatusBarTheme (see App) for the bar at the bottom, which MAUI has no
    // property for.
    private void UseLightNavigationIcons()
    {
        if (Window is { } window && WindowCompat.GetInsetsController(window, window.DecorView) is { } bars)
            bars.AppearanceLightNavigationBars = false;
    }
}