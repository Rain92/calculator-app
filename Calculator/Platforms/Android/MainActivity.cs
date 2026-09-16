using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Calculator;

// Portrait only. The keypad is 6 columns by 8 rows of CalcButton, each with a fixed
// HeightRequest, and nothing on the page scrolls — in landscape the bottom rows and the "=" key
// simply fall off the screen. ConfigChanges.Orientation stays declared so that a rotation the
// system forces anyway (Android 16 ignores this lock on large screens) is handled in place
// rather than by recreating the Activity.
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density |
                           ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection)]
public class MainActivity : MauiAppCompatActivity
{
}