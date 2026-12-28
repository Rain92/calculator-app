using Calculator.Core.Evaluation;
using Calculator.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Calculator.Controls;

/// <summary>
/// Custom calculator button with 3D shading, edge highlights, and asymmetric rounded corners
/// (slightly larger radius on bottom corners) to match physical calculator aesthetics.
/// A modifier key (SHIFT, hyp) shows as lit ("latched") while it is active. A key can show a
/// piece of real mathematics instead of text (<see cref="GlyphText"/>), drawn by the same layout
/// engine as the display, so e.g. the fraction key looks exactly like the template it inserts.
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

    /// <summary>
    /// Expression in <see cref="MathText"/> form to draw on the face instead of <see cref="ButtonText"/>,
    /// e.g. "frac(,)" for an empty stacked fraction. Empty: show the text label.
    /// </summary>
    public static readonly BindableProperty GlyphTextProperty =
        BindableProperty.Create(nameof(GlyphText), typeof(string), typeof(CalcButton), "", propertyChanged: OnGlyphTextChanged);

    /// <summary>Lit appearance for a modifier key that is currently active.</summary>
    public static readonly BindableProperty IsLatchedProperty =
        BindableProperty.Create(nameof(IsLatched), typeof(bool), typeof(CalcButton), false, propertyChanged: OnVisualPropertyChanged);

    /// <summary>What a screen reader calls the key. Empty: the label, which "7" or "DEL" need no more than.</summary>
    public static readonly BindableProperty SpokenNameProperty =
        BindableProperty.Create(nameof(SpokenName), typeof(string), typeof(CalcButton), "", propertyChanged: OnVisualPropertyChanged);

    /// <summary>Factor for <see cref="ButtonHeight"/>, below 1 where the window is too low for the whole keypad.</summary>
    public static readonly BindableProperty HeightScaleProperty =
        BindableProperty.Create(nameof(HeightScale), typeof(double), typeof(CalcButton), 1.0, propertyChanged: OnVisualPropertyChanged);

    public string SpokenName { get => (string)GetValue(SpokenNameProperty); set => SetValue(SpokenNameProperty, value); }
    public double HeightScale { get => (double)GetValue(HeightScaleProperty); set => SetValue(HeightScaleProperty, value); }
    public string ButtonText { get => (string)GetValue(ButtonTextProperty); set => SetValue(ButtonTextProperty, value); }
    public double ButtonFontSize { get => (double)GetValue(ButtonFontSizeProperty); set => SetValue(ButtonFontSizeProperty, value); }
    public Color ButtonTextColor { get => (Color)GetValue(ButtonTextColorProperty); set => SetValue(ButtonTextColorProperty, value); }
    public Color ButtonBackgroundColor { get => (Color)GetValue(ButtonBackgroundColorProperty); set => SetValue(ButtonBackgroundColorProperty, value); }
    public double ButtonHeight { get => (double)GetValue(ButtonHeightProperty); set => SetValue(ButtonHeightProperty, value); }
    public bool IsBold { get => (bool)GetValue(IsBoldProperty); set => SetValue(IsBoldProperty, value); }
    public bool IsLatched { get => (bool)GetValue(IsLatchedProperty); set => SetValue(IsLatchedProperty, value); }
    public string GlyphText { get => (string)GetValue(GlyphTextProperty); set => SetValue(GlyphTextProperty, value); }

    public event EventHandler? Clicked;

    private Border _outerBorder = null!;
    private Border _innerBorder = null!;
    private Label _label = null!;
    private MathView? _glyph;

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

        RebuildGlyph();
        ApplyVisualProperties();
    }

    private void RebuildGlyph()
    {
        if (string.IsNullOrWhiteSpace(GlyphText))
        {
            _glyph = null;
            _innerBorder.Content = _label;
            return;
        }
        _glyph ??= new MathView
        {
            InputTransparent = true,   // taps go to the button's gesture recogniser
            ShrinkToFit = true,
            HorizontalContentAlignment = MathHorizontalAlignment.Center,
            VerticalContentAlignment = MathVerticalAlignment.Center,
            ContentPadding = new Thickness(0),
            BackgroundColor = Colors.Transparent,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };
        _glyph.Content = MathText.Parse(GlyphText);
        _innerBorder.Content = _glyph;
    }

    private void ApplyVisualProperties()
    {
        var bg = ButtonBackgroundColor;

        // A latched modifier key lights up: a brighter face and a white rim.
        if (IsLatched) bg = ScaleColor(bg, 1.3f);

        // Subtle highlight for top/left bevel — just slightly lighter than the face.
        var highlightColor = ScaleColor(bg, 1.15f).WithAlpha(0.6f);
        // Dark edge color for the outer border (simulates shadow/depth underneath).
        var edgeColor = ScaleColor(bg, 0.45f);

        _innerBorder.BackgroundColor = bg;
        _innerBorder.Stroke = new SolidColorBrush(IsLatched ? Colors.White : highlightColor);
        _innerBorder.StrokeThickness = IsLatched ? 2 : 1;
        _outerBorder.BackgroundColor = edgeColor;

        // A lower key needs smaller print, but not in proportion: the small labels have room to spare.
        double height = ButtonHeight * HeightScale;
        double fontSize = Math.Min(ButtonFontSize, height * 0.45);

        _label.Text = ButtonText;
        _label.FontSize = fontSize;
        _label.TextColor = ButtonTextColor;
        _label.FontAttributes = IsBold ? FontAttributes.Bold : FontAttributes.None;

        if (_glyph is not null)
        {
            _glyph.FontSize = fontSize;
            _glyph.InkColor = ButtonTextColor;
            _glyph.PlaceholderColor = ButtonTextColor.WithAlpha(0.55f);
            _glyph.WidthRequest = ButtonFontSize * 2.2;
            _glyph.HeightRequest = Math.Max(10, height - 14);
        }

        HeightRequest = height;

        string name = SpokenName.Length > 0 ? SpokenName : ButtonText;
        SemanticProperties.SetDescription(this, IsLatched ? $"{name}, on" : name);
    }

    private static void OnGlyphTextChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is CalcButton btn)
        {
            btn.RebuildGlyph();
            btn.ApplyVisualProperties();
        }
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
        // The key acts first and is animated afterwards. Waiting for the animation delayed every key
        // by 60 ms, and two keys whose animations ended in the same slow frame could take effect in
        // the wrong order: AC followed quickly by 1 cleared the 1.
        Clicked?.Invoke(this, EventArgs.Empty);
        await this.ScaleToAsync(0.92, 60, Easing.CubicIn);
        await this.ScaleToAsync(1.0, 60, Easing.CubicOut);
    }
}
