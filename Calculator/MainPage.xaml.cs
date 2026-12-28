using Calculator.Controls;
using Calculator.Core;
using Calculator.Core.Display;
using Calculator.Core.Editing;
using Calculator.Core.Layout;
using Calculator.Services;

namespace Calculator;

public partial class MainPage : ContentPage
{
    // All calculator state lives in the Core session: the structured expression being edited,
    // the angle mode, Ans, and the S⇔D display mode. This class only maps buttons to session
    // calls and pushes the session's rows into the two MathView controls.
    private readonly CalculatorSession _session = new();
    private bool _shiftActive;
    private bool _hypActive;

    private const int BlinkIntervalMs = 500;
    private IDispatcherTimer? _blinkTimer;
    private EventHandler? _blinkHandler;
    private bool _caretVisible = true;

    private static readonly Color InkColor = Color.FromArgb("#2A2A2A");
    private static readonly Color PlaceholderColor = Color.FromArgb("#8FA396");
    private static readonly Color PreviewColor = Color.FromArgb("#5A5A5A");
    private static readonly Color ResultColor = Color.FromArgb("#111111");
    private static readonly Color ErrorColor = Color.FromArgb("#B00020");
    private static readonly Color PanelColor = Color.FromArgb("#D4E8D4");

    private const string ShowDecimalKey = "ShowDecimal";
    private const string UseRadiansKey = "UseRadians";
    private const string SessionKey = "Session";

    public MainPage()
    {
        InitializeComponent();
        _session.ShowDecimal = Preferences.Default.Get(ShowDecimalKey, false);
        _session.UseRadians = Preferences.Default.Get(UseRadiansKey, true);
        _session.RestoreState(Preferences.Default.Get(SessionKey, ""));
        ExpressionView.InkColor = InkColor;
        ExpressionView.PlaceholderColor = PlaceholderColor;
        ExpressionView.ScrollHintBackground = PanelColor;
        ResultView.PlaceholderColor = PlaceholderColor;
        ResultView.ScrollHintBackground = PanelColor;
        ExpressionView.CaretRequested += OnCaretRequested;
        ResultView.LongPressed += OnResultLongPressed;
        PageGrid.SizeChanged += (_, _) => FitKeypad();
        DisplayGrid.SizeChanged += (_, _) => ResultView.HeightRequest = KeypadSizing.ResultHeight(DisplayGrid.Height);
        Loaded += (_, _) => FollowWindow();
        UpdateDisplay();
        StartBlinkTimer();
    }

    // ===== Keeping the session =====

    // Android may end the process of an app in the background at any time and starts over with a new
    // page, so whatever is on screen is stored on the way out.
    private Window? _window;

    private void FollowWindow()
    {
        if (ReferenceEquals(_window, Window)) return;
        if (_window is not null) _window.Stopped -= OnWindowStopped;
        _window = Window;
        if (_window is not null) _window.Stopped += OnWindowStopped;
    }

    private void OnWindowStopped(object? sender, EventArgs e) => Preferences.Default.Set(SessionKey, _session.SaveState());

    // ===== Fitting the window =====

    private double _keyScale = 1;

    private void FitKeypad()
    {
        double usable = PageGrid.Height - PageGrid.Padding.VerticalThickness;
        if (usable <= 0 || Keypad.DesiredSize.Height <= 0) return;

        var rows = Keypad.Children.OfType<Grid>().Select(row => row.Children.OfType<CalcButton>().ToList()).Where(row => row.Count > 0).ToList();
        double keys = rows.Sum(row => row.Max(key => key.ButtonHeight));
        double spacing = Keypad.DesiredSize.Height - keys * _keyScale;
        double available = usable - StatusPanel.DesiredSize.Height - DisplayPanel.Margin.VerticalThickness;

        var (scale, height) = KeypadSizing.Fit(available, keys, spacing);
        // No limit where the keypad fits, or a rounding error would be enough to make it scroll.
        KeypadScroller.MaximumHeightRequest = height < spacing + scale * keys - 1 ? height : double.PositiveInfinity;
        if (Math.Abs(scale - _keyScale) < 0.001) return;
        _keyScale = scale;
        foreach (var key in rows.SelectMany(row => row)) key.HeightScale = scale;
    }

    // ===== Display =====

    // The timer's Tick closure captures this page, so a running timer keeps the whole page tree
    // alive. Android recreates the Activity (and with it MainPage) on a font-scale or locale
    // change, which would leave one live page per change behind.
    protected override void OnAppearing()
    {
        base.OnAppearing();
        StartBlinkTimer();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        StopBlinkTimer();
    }

    private void StartBlinkTimer()
    {
        if (_blinkTimer != null) return;
        _blinkTimer = Dispatcher.CreateTimer();
        _blinkTimer.Interval = TimeSpan.FromMilliseconds(BlinkIntervalMs);
        _blinkHandler = (_, _) =>
        {
            _caretVisible = !_caretVisible;
            ExpressionView.CaretVisible = _caretVisible && _session.IsEditing;
        };
        _blinkTimer.Tick += _blinkHandler;
        _blinkTimer.Start();
    }

    private void StopBlinkTimer()
    {
        if (_blinkTimer is null) return;
        _blinkTimer.Stop();
        if (_blinkHandler is not null) _blinkTimer.Tick -= _blinkHandler;
        _blinkHandler = null;
        _blinkTimer = null;
    }

    private void UpdateDisplay()
    {
        ExpressionView.Content = _session.Editor.Root;
        ExpressionView.Caret = _session.Editor.Cursor;
        _caretVisible = true;
        ExpressionView.CaretVisible = _session.IsEditing;

        ResultView.InkColor = _session.Error is not null ? ErrorColor
            : _session.HasCommittedResult ? ResultColor
            : PreviewColor;
        ResultView.Content = _session.ResultRow();

        // Both are drawings, and a screen reader can only read what it is told.
        SemanticProperties.SetDescription(ExpressionView,
            _session.Editor.IsEmpty ? "Expression, empty" : "Expression, " + RowText.ToText(_session.Editor.Root));
        SemanticProperties.SetDescription(ResultView, SpokenResult);

        LblShiftIndicator.Text = _shiftActive ? "SHIFT" : "";
        LblHypIndicator.Text = _hypActive ? "HYP" : "";
        LblAngleMode.Text = _session.UseRadians ? "RAD" : "DEG";
        LblDisplayMode.Text = _session.ShowDecimal ? "D" : "S";
        BtnAngle.ButtonText = _session.UseRadians ? "RAD" : "DEG";

        // The modifier keys light up while latched; the other keys are left as they are.
        BtnShift.IsLatched = _shiftActive;
        BtnHyp.IsLatched = _hypActive;
    }

    private string SpokenResult => _session.Error ?? (_session.ResultText() is { } text ? "Result, " + text : "No result");

    // Casio semantics: SHIFT applies to the very next key and is then gone, even if that key has
    // no SHIFT function — otherwise "SHIFT 5 (" inserted abs(▢) instead of "(". hyp is a prefix for
    // the trig keys only, so it survives the digits typed before them.
    private void ResetShift()
    {
        _shiftActive = false;
        UpdateDisplay();
    }

    private void ResetModifiers()
    {
        _shiftActive = false;
        _hypActive = false;
        UpdateDisplay();
    }

    private static string GetButtonText(object? sender) => sender switch
    {
        Controls.CalcButton cb => cb.ButtonText,
        Button b => b.Text,
        _ => "",
    };

    // ===== Digits and operators =====

    private void OnNumberClicked(object? sender, EventArgs e)
    {
        string text = GetButtonText(sender);
        if (text.Length == 1 && char.IsAsciiDigit(text[0])) _session.Digit(text[0]);
        ResetShift();
    }

    private void OnDecimalClicked(object? sender, EventArgs e)
    {
        _session.DecimalPoint();
        ResetShift();
    }

    private void OnOperatorClicked(object? sender, EventArgs e)
    {
        switch (GetButtonText(sender))
        {
            case "×": _session.Multiply(); break;
            case "÷": _session.Divide(); break;
            case "−": _session.Subtract(); break;
            case "+": _session.Add(); break;
        }
        ResetShift();
    }

    // ===== Clear, delete, equals, S⇔D =====

    private void OnClearClicked(object? sender, EventArgs e)
    {
        _session.Clear();
        ResetModifiers();
    }

    private void OnDeleteClicked(object? sender, EventArgs e)
    {
        _session.Delete();
        ResetShift();
    }

    private void OnEqualsClicked(object? sender, EventArgs e)
    {
        _session.Evaluate();
        ResetModifiers();
        SemanticScreenReader.Default.Announce(SpokenResult);
    }

    private void OnToggleDisplayClicked(object? sender, EventArgs e)
    {
        _session.ToggleDisplayMode();
        Preferences.Default.Set(ShowDecimalKey, _session.ShowDecimal);
        ResetShift();
    }

    // ===== Cursor =====

    // ◀ / ▶ move the cursor; with SHIFT they step through the history of evaluated expressions.
    private void OnCursorLeft(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.HistoryBack(); else _session.Left();
        ResetShift();
    }

    private void OnCursorRight(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.HistoryForward(); else _session.Right();
        ResetShift();
    }

    // A tap on the expression moves the cursor to the nearest position, including into
    // fraction numerators, exponents and other boxes.
    private void OnCaretRequested(object? sender, Cursor cursor)
    {
        _session.SetCursor(cursor);
        ResetShift();
    }

    // ===== Scientific functions =====

    private void OnSinClicked(object? sender, EventArgs e) => Trig(FunctionKind.Sin, FunctionKind.Asin, FunctionKind.Sinh, FunctionKind.Asinh);
    private void OnCosClicked(object? sender, EventArgs e) => Trig(FunctionKind.Cos, FunctionKind.Acos, FunctionKind.Cosh, FunctionKind.Acosh);
    private void OnTanClicked(object? sender, EventArgs e) => Trig(FunctionKind.Tan, FunctionKind.Atan, FunctionKind.Tanh, FunctionKind.Atanh);

    private void Trig(FunctionKind plain, FunctionKind inverse, FunctionKind hyperbolic, FunctionKind inverseHyperbolic)
    {
        var fn = (_shiftActive, _hypActive) switch
        {
            (true, true) => inverseHyperbolic,
            (true, false) => inverse,
            (false, true) => hyperbolic,
            _ => plain,
        };
        _session.Function(fn);
        ResetModifiers();
    }

    private void OnLogClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.TenPower(); else _session.Log();
        ResetShift();
    }

    private void OnLnClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.EPower(); else _session.Ln();
        ResetShift();
    }

    private void OnSqrtClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.CubeRoot(); else _session.Sqrt();
        ResetShift();
    }

    // x² key; SHIFT gives x³.
    private void OnSquareClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Cube(); else _session.Square();
        ResetShift();
    }

    // ∫dx key; SHIFT gives d/dx.
    private void OnIntegralClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Derivative(); else _session.Integral();
        ResetShift();
    }

    // Fraction key: wraps the operand on its left into a stacked fraction (÷ stays inline).
    private void OnFractionClicked(object? sender, EventArgs e)
    {
        _session.Fraction();
        ResetShift();
    }

    // Σ key; SHIFT gives Π.
    private void OnSumClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Product(); else _session.Sum();
        ResetShift();
    }

    // xⁿ key; SHIFT gives its inverse ⁿ√.
    private void OnPowerClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.NthRoot(); else _session.Power();
        ResetShift();
    }

    // SHIFT turns x⁻¹ into x! (factorial); the default is the reciprocal.
    private void OnInverseClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Factorial(); else _session.Reciprocal();
        ResetShift();
    }

    private void OnLogBaseClicked(object? sender, EventArgs e)
    {
        _session.LogBase();
        ResetShift();
    }

    // nPr key; SHIFT gives nCr.
    private void OnNprClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Combination(); else _session.Permutation();
        ResetShift();
    }


    // ===== Constants and specials =====

    // π key; SHIFT gives the integration variable X.
    private void OnPiClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Variable(); else _session.Pi();
        ResetShift();
    }

    private void OnEulerClicked(object? sender, EventArgs e)
    {
        _session.Euler();
        ResetShift();
    }

    private void OnExpClicked(object? sender, EventArgs e)
    {
        _session.Exp10();
        ResetShift();
    }

    private void OnAnsClicked(object? sender, EventArgs e)
    {
        _session.Ans();
        ResetShift();
    }

    // ( key; SHIFT gives |x|.
    private void OnOpenParenClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Abs(); else _session.OpenParen();
        ResetShift();
    }

    // ) key; SHIFT gives the postfix %.
    private void OnCloseParenClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Percent(); else _session.CloseParen();
        ResetShift();
    }

    // ===== Copying the result =====

    // A long press on the result puts it on the clipboard as one line of plain text. It copies what
    // is on display, including the dim live preview of a half-typed expression — the number is
    // there to be read, so it should be there to be taken. An error message copies nothing.
    private async void OnResultLongPressed(object? sender, EventArgs e)
    {
        if (_session.ResultText() is not { } text) return;
        try
        {
            await Clipboard.Default.SetTextAsync(text);
        }
        catch
        {
            return;   // no clipboard (a desktop session without one, say): stay silent
        }
        HapticHelper.Tap();
        // Android 13 and up puts up its own clipboard confirmation, and showing a second one next
        // to it just reads as a glitch — so the in-app pill is for the older versions that stay
        // silent. Below API 33 the haptic would otherwise be the only sign anything happened.
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) return;
        try
        {
            await ShowCopiedToast();
        }
        catch
        {
            // An async void handler takes the process down with it, and a confirmation animation
            // interrupted by the page going away is not worth that.
            CopiedToast.IsVisible = false;
        }
    }

    // Each press restarts the toast, so holding the result twice in a row does not end up with two
    // overlapping fades racing to set the opacity.
    private int _toastGeneration;

    private async Task ShowCopiedToast()
    {
        int generation = ++_toastGeneration;
        CopiedToast.IsVisible = true;
        await CopiedToast.FadeToAsync(1, 110);
        await Task.Delay(750);
        if (generation != _toastGeneration) return;
        await CopiedToast.FadeToAsync(0, 260);
        if (generation != _toastGeneration) return;
        CopiedToast.IsVisible = false;
    }

    // ===== Mode controls =====

    private void OnShiftClicked(object? sender, EventArgs e)
    {
        _shiftActive = !_shiftActive;
        UpdateDisplay();
    }

    private void OnHypClicked(object? sender, EventArgs e)
    {
        _hypActive = !_hypActive;
        UpdateDisplay();
    }

    // RAD/DEG toggle; the key's own label shows the current unit.
    private void OnAngleModeClicked(object? sender, EventArgs e)
    {
        _session.UseRadians = !_session.UseRadians;
        Preferences.Default.Set(UseRadiansKey, _session.UseRadians);
        ResetShift();
    }
}
