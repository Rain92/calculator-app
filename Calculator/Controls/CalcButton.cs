using Calculator.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Calculator.Controls;

/// <summary>Which modifier keys are currently latched on the keypad.</summary>
public enum KeyModifier { None, Shift, Hyp, ShiftHyp }

/// <summary>
/// Custom calculator button with 3D shading, edge highlights, and asymmetric rounded corners
/// (slightly larger radius on bottom corners) to match physical calculator aesthetics.
/// While SHIFT and/or hyp are active the face shows the function that a press will perform
/// (gold for SHIFT, red for hyp) so the modifier state is visible on the keys themselves;
/// the modifier keys show as lit ("latched") while active.
/// </summary>
public class CalcButton : ContentView
{
    public static readonly Color ShiftColor = Color.FromArgb("#FFD700");
    public static readonly Color HypColor = Color.FromArgb("#FF6666");

    public static readonly BindableProperty ButtonTextProperty =
        BindableProperty.Create(nameof(ButtonText), typeof(string), typeof(CalcButton), "", propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty ButtonFontSizeProperty =
        BindableProperty.Create(nameof(ButtonFontSize), typeof(double), typeof(CalcButton), 14.0, propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty ButtonTextColorProperty =
        BindableProperty.Create(nameof(ButtonTextColor), typeof(Color), typeof(CalcButton), Colors.White, propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty ButtonBackgroundColorProperty =
        BindableProperty.Create(nameof(ButtonBackgroundColor), typeof(Color), typeof(CalcButton), Color.FromArgb("#3D3D3D"), propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty ButtonHeightProperty =
        BindableProperty.Create(nameof(ButtonHeight), typeof(double), typeof(CalcButton), 48.0, propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty IsBoldProperty =
        BindableProperty.Create(nameof(IsBold), typeof(bool), typeof(CalcButton), false, propertyChanged: OnVisualPropertyChanged);

    /// <summary>Label shown while SHIFT is active (empty: the key has no SHIFT function).</summary>
    public static readonly BindableProperty ShiftTextProperty =
        BindableProperty.Create(nameof(ShiftText), typeof(string), typeof(CalcButton), "", propertyChanged: OnVisualPropertyChanged);

    /// <summary>Label shown while hyp is active.</summary>
    public static readonly BindableProperty HypTextProperty =
        BindableProperty.Create(nameof(HypText), typeof(string), typeof(CalcButton), "", propertyChanged: OnVisualPropertyChanged);

    /// <summary>Label shown while both SHIFT and hyp are active.</summary>
    public static readonly BindableProperty ShiftHypTextProperty =
        BindableProperty.Create(nameof(ShiftHypText), typeof(string), typeof(CalcButton), "", propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty ActiveModifierProperty =
        BindableProperty.Create(nameof(ActiveModifier), typeof(KeyModifier), typeof(CalcButton), KeyModifier.None, propertyChanged: OnVisualPropertyChanged);

    /// <summary>Lit appearance for a modifier key that is currently active.</summary>
    public static readonly BindableProperty IsLatchedProperty =
        BindableProperty.Create(nameof(IsLatched), typeof(bool), typeof(CalcButton), false, propertyChanged: OnVisualPropertyChanged);

    public string ButtonText { get => (string)GetValue(ButtonTextProperty); set => SetValue(ButtonTextProperty, value); }
    public double ButtonFontSize { get => (double)GetValue(ButtonFontSizeProperty); set => SetValue(ButtonFontSizeProperty, value); }
    public Color ButtonTextColor { get => (Color)GetValue(ButtonTextColorProperty); set => SetValue(ButtonTextColorProperty, value); }
    public Color ButtonBackgroundColor { get => (Color)GetValue(ButtonBackgroundColorProperty); set => SetValue(ButtonBackgroundColorProperty, value); }
    public double ButtonHeight { get => (double)GetValue(ButtonHeightProperty); set => SetValue(ButtonHeightProperty, value); }
    public bool IsBold { get => (bool)GetValue(IsBoldProperty); set => SetValue(IsBoldProperty, value); }
    public string ShiftText { get => (string)GetValue(ShiftTextProperty); set => SetValue(ShiftTextProperty, value); }
    public string HypText { get => (string)GetValue(HypTextProperty); set => SetValue(HypTextProperty, value); }
    public string ShiftHypText { get => (string)GetValue(ShiftHypTextProperty); set => SetValue(ShiftHypTextProperty, value); }
    public KeyModifier ActiveModifier { get => (KeyModifier)GetValue(ActiveModifierProperty); set => SetValue(ActiveModifierProperty, value); }
    public bool IsLatched { get => (bool)GetValue(IsLatchedProperty); set => SetValue(IsLatchedProperty, value); }

    public event EventHandler? Clicked;

    private Border _outerBorder = null!;
    private Border _innerBorder = null!;
    private Label _label = null!;

    public CalcButton()
    {
        // Fill the cell's width (buttons span their column) but center vertically.
        HorizontalOptions = LayoutOptions.Fill;
        VerticalOptions = LayoutOptions.Center;
        BuildButton();
    }

    private void BuildButton()
    {
        var tapGesture = new TapGestureRecognizer();
        tapGesture.Tapped += OnTapped;

        // Outer border - the darker "bottom/side edge" visible beneath the inner face.
        _outerBorder = new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(6, 6, 10, 10) },
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            Padding = new Thickness(0, 0, 0, 2),
            Shadow = new Shadow
            {
                Brush = new SolidColorBrush(Color.FromArgb("#000000")),
                Offset = new Point(0, 1.5),
                Radius = 2,
                Opacity = 0.6f
            }
        };

        _label = new Label
        {
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.NoWrap,
        };

        // Inner border - the button face with a thin, subtle lighter stroke for bevel.
        _innerBorder = new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(5, 5, 9, 9) },
            StrokeThickness = 1,
            Padding = new Thickness(4, 3),
            Content = _label
        };

        _outerBorder.Content = _innerBorder;
        Content = _outerBorder;
        GestureRecognizers.Add(tapGesture);

        ApplyVisualProperties();
    }

    /// <summary>The label and accent colour the face should show for the active modifier.</summary>
    private (string Text, Color? Accent) ResolveFace()
    {
        bool has(string s) => !string.IsNullOrWhiteSpace(s);
        switch (ActiveModifier)
        {
            case KeyModifier.Shift when has(ShiftText):
                return (ShiftText, ShiftColor);
            case KeyModifier.Hyp when has(HypText):
                return (HypText, HypColor);
            case KeyModifier.ShiftHyp when has(ShiftHypText):
                return (ShiftHypText, ShiftColor);
            case KeyModifier.ShiftHyp when has(ShiftText):
                return (ShiftText, ShiftColor);
            case KeyModifier.ShiftHyp when has(HypText):
                return (HypText, HypColor);
            default:
                return (ButtonText, null);
        }
    }

    private void ApplyVisualProperties()
    {
        var bg = ButtonBackgroundColor;
        var (text, accent) = ResolveFace();

        // A latched modifier key lights up: a brighter face and a white rim.
        if (IsLatched) bg = ScaleColor(bg, 1.3f);

        // Subtle highlight for top/left bevel — just slightly lighter than the face.
        var highlightColor = ScaleColor(bg, 1.15f).WithAlpha(0.6f);
        // Dark edge color for the outer border (simulates shadow/depth underneath).
        var edgeColor = ScaleColor(bg, 0.45f);

        _innerBorder.BackgroundColor = bg;
        _innerBorder.Stroke = new SolidColorBrush(accent ?? (IsLatched ? Colors.White : highlightColor));
        _innerBorder.StrokeThickness = accent is not null || IsLatched ? 2 : 1;
        _outerBorder.BackgroundColor = edgeColor;

        _label.Text = text;
        _label.FontSize = accent is null ? ButtonFontSize : Math.Min(ButtonFontSize, 12);
        _label.TextColor = accent ?? ButtonTextColor;
        _label.FontAttributes = IsBold || accent is not null ? FontAttributes.Bold : FontAttributes.None;

        HeightRequest = ButtonHeight;
    }

    private static Color ScaleColor(Color c, float factor)
        => Color.FromRgba(Math.Min(1f, c.Red * factor), Math.Min(1f, c.Green * factor), Math.Min(1f, c.Blue * factor), 1f);

    private static void OnVisualPropertyChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is CalcButton btn)
            btn.ApplyVisualProperties();
    }

    private async void OnTapped(object? sender, TappedEventArgs e)
    {
        HapticHelper.Tap();
        await this.ScaleToAsync(0.92, 60, Easing.CubicIn);
        Clicked?.Invoke(this, EventArgs.Empty);
        await this.ScaleToAsync(1.0, 60, Easing.CubicOut);
    }
}
