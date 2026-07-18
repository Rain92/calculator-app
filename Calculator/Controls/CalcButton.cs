using Calculator.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Calculator.Controls;

/// <summary>
/// Custom calculator button with 3D shading, edge highlights, and asymmetric rounded corners
/// (slightly larger radius on bottom corners) to match physical calculator aesthetics.
/// </summary>
public class CalcButton : ContentView
{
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

    public static readonly BindableProperty SubTextProperty =
        BindableProperty.Create(nameof(SubText), typeof(string), typeof(CalcButton), "", propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty SubTextColorProperty =
        BindableProperty.Create(nameof(SubTextColor), typeof(Color), typeof(CalcButton), Color.FromArgb("#FFD700"), propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty SubText2Property =
        BindableProperty.Create(nameof(SubText2), typeof(string), typeof(CalcButton), "", propertyChanged: OnVisualPropertyChanged);

    public static readonly BindableProperty SubText2ColorProperty =
        BindableProperty.Create(nameof(SubText2Color), typeof(Color), typeof(CalcButton), Color.FromArgb("#FF6666"), propertyChanged: OnVisualPropertyChanged);

    public string ButtonText { get => (string)GetValue(ButtonTextProperty); set => SetValue(ButtonTextProperty, value); }
    public double ButtonFontSize { get => (double)GetValue(ButtonFontSizeProperty); set => SetValue(ButtonFontSizeProperty, value); }
    public Color ButtonTextColor { get => (Color)GetValue(ButtonTextColorProperty); set => SetValue(ButtonTextColorProperty, value); }
    public Color ButtonBackgroundColor { get => (Color)GetValue(ButtonBackgroundColorProperty); set => SetValue(ButtonBackgroundColorProperty, value); }
    public double ButtonHeight { get => (double)GetValue(ButtonHeightProperty); set => SetValue(ButtonHeightProperty, value); }
    public bool IsBold { get => (bool)GetValue(IsBoldProperty); set => SetValue(IsBoldProperty, value); }
    public string SubText { get => (string)GetValue(SubTextProperty); set => SetValue(SubTextProperty, value); }
    public Color SubTextColor { get => (Color)GetValue(SubTextColorProperty); set => SetValue(SubTextColorProperty, value); }
    public string SubText2 { get => (string)GetValue(SubText2Property); set => SetValue(SubText2Property, value); }
    public Color SubText2Color { get => (Color)GetValue(SubText2ColorProperty); set => SetValue(SubText2ColorProperty, value); }

    public event EventHandler? Clicked;

    private Border _outerBorder = null!;
    private Border _innerBorder = null!;
    private Label _label = null!;
    private Label _subLabel = null!;
    private Label _subLabel2 = null!;

    public CalcButton()
    {
        // Fill the cell's width (buttons span their column) but center vertically. The
        // scientific rows use '*' (expand-to-fill) heights, so centering keeps the
        // fixed-height 3D face from stretching while top/bottom gaps grow to fill the screen.
        HorizontalOptions = LayoutOptions.Fill;
        VerticalOptions = LayoutOptions.Center;
        BuildButton();
    }

    private void BuildButton()
    {
        var tapGesture = new TapGestureRecognizer();
        tapGesture.Tapped += OnTapped;

        // Outer border - the darker "bottom/side edge" visible beneath the inner face
        // Creates the 3D raised look by being a slightly larger, darker shape behind
        _outerBorder = new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(6, 6, 10, 10) },
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            Padding = new Thickness(0, 0, 0, 2), // extra padding at bottom = visible dark edge below
            Shadow = new Shadow
            {
                Brush = new SolidColorBrush(Color.FromArgb("#000000")),
                Offset = new Point(0, 1.5),
                Radius = 2,
                Opacity = 0.6f
            }
        };

        // Small caption shown ABOVE the main label — used for a button's shifted/alt function
        // (set via SubText/SubTextColor, gold for SHIFT). Hidden when empty.
        _subLabel = new Label
        {
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            FontSize = 7,
            TextColor = SubTextColor,
            IsVisible = false
        };

        // Optional second caption below the first, in red, for the HYP alternative.
        _subLabel2 = new Label
        {
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            FontSize = 7,
            TextColor = SubText2Color,
            IsVisible = false
        };

        // Main label
        _label = new Label
        {
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        };

        var stack = new VerticalStackLayout
        {
            Spacing = 0,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Children = { _subLabel, _subLabel2, _label }
        };

        // Inner border - the button face with a thin, subtle lighter stroke for bevel
        _innerBorder = new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(5, 5, 9, 9) },
            StrokeThickness = 1,
            Padding = new Thickness(4, 3),
            Content = stack
        };

        _outerBorder.Content = _innerBorder;

        Content = _outerBorder;
        GestureRecognizers.Add(tapGesture);

        ApplyVisualProperties();
    }

    private void ApplyVisualProperties()
    {
        var bg = ButtonBackgroundColor;

        // Subtle highlight for top/left bevel — just slightly lighter than the face
        float highlightFactor = 1.15f;
        var highlightColor = Color.FromRgba(
            Math.Min(1f, bg.Red * highlightFactor),
            Math.Min(1f, bg.Green * highlightFactor),
            Math.Min(1f, bg.Blue * highlightFactor),
            0.6f); // semi-transparent so it's subtle

        // Dark edge color for the outer border (simulates shadow/depth underneath)
        float darkFactor = 0.45f;
        var edgeColor = Color.FromRgba(
            bg.Red * darkFactor,
            bg.Green * darkFactor,
            bg.Blue * darkFactor,
            1f);

        _innerBorder.BackgroundColor = bg;
        _innerBorder.Stroke = new SolidColorBrush(highlightColor);
        _outerBorder.BackgroundColor = edgeColor;

        // Update the upper caption(s): SHIFT alt (gold) and HYP alt (red).
        bool hasSub = !string.IsNullOrWhiteSpace(SubText);
        _subLabel.Text = SubText;
        _subLabel.TextColor = SubTextColor;
        _subLabel.IsVisible = hasSub;

        bool hasSub2 = !string.IsNullOrWhiteSpace(SubText2);
        _subLabel2.Text = SubText2;
        _subLabel2.TextColor = SubText2Color;
        _subLabel2.IsVisible = hasSub2;

        _label.Text = ButtonText;
        _label.FontSize = ButtonFontSize;
        _label.TextColor = ButtonTextColor;
        _label.FontAttributes = IsBold ? FontAttributes.Bold : FontAttributes.None;

        HeightRequest = ButtonHeight;
    }

    private static void OnVisualPropertyChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is CalcButton btn)
            btn.ApplyVisualProperties();
    }

    private async void OnTapped(object? sender, TappedEventArgs e)
    {
        // Short touch feedback the instant the button is pressed.
        HapticHelper.Tap();

        // Press animation
        await this.ScaleToAsync(0.92, 60, Easing.CubicIn);
        Clicked?.Invoke(this, EventArgs.Empty);
        await this.ScaleToAsync(1.0, 60, Easing.CubicOut);
    }
}



