using Microsoft.Extensions.DependencyInjection;

namespace Calculator;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // The page is dark whatever the system theme is, so the clock and the battery have to be drawn
        // light. Left to follow the theme they were black on #1A1A1A.
        return new Window(new AppShell()) { StatusBarTheme = StatusBarTheme.Dark };
    }
}