using Calculator.Controls;
using Calculator.Core;
using Calculator.Core.Editing;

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
    private bool _caretVisible = true;

    private static readonly Color InkColor = Color.FromArgb("#2A2A2A");
    private static readonly Color PlaceholderColor = Color.FromArgb("#8FA396");
    private static readonly Color PreviewColor = Color.FromArgb("#5A5A5A");
    private static readonly Color ResultColor = Color.FromArgb("#111111");
    private static readonly Color ErrorColor = Color.FromArgb("#B00020");
    private static readonly Color PanelColor = Color.FromArgb("#D4E8D4");

    // Every key on the pad, so the SHIFT/hyp state can be pushed to all of them at once.
    private readonly List<CalcButton> _keys = new();

    public MainPage()
    {
        InitializeComponent();
        ExpressionView.InkColor = InkColor;
        ExpressionView.PlaceholderColor = PlaceholderColor;
        ExpressionView.ScrollHintBackground = PanelColor;
        ResultView.PlaceholderColor = PlaceholderColor;
        ResultView.ScrollHintBackground = PanelColor;
        ExpressionView.CaretRequested += OnCaretRequested;
        CollectKeys(Content, _keys);
        UpdateDisplay();
        StartBlinkTimer();
    }

    private static void CollectKeys(IView? view, List<CalcButton> keys)
    {
        switch (view)
        {
            case CalcButton key:
                keys.Add(key);
                break;
            case Microsoft.Maui.ILayout layout:
                foreach (var child in layout) CollectKeys(child, keys);
                break;
            case IContentView content:
                CollectKeys(content.Content as IView, keys);
                break;
        }
    }

    // ===== Display =====

    private void StartBlinkTimer()
    {
        if (_blinkTimer != null) return;
        _blinkTimer = Dispatcher.CreateTimer();
        _blinkTimer.Interval = TimeSpan.FromMilliseconds(BlinkIntervalMs);
        _blinkTimer.Tick += (_, _) =>
        {
            _caretVisible = !_caretVisible;
            ExpressionView.CaretVisible = _caretVisible && !_session.HasCommittedResult;
        };
        _blinkTimer.Start();
    }

    private void UpdateDisplay()
    {
        ExpressionView.Content = _session.Editor.Root;
        ExpressionView.Caret = _session.Editor.Cursor;
        _caretVisible = true;
        ExpressionView.CaretVisible = !_session.HasCommittedResult;

        ResultView.InkColor = _session.Error is not null ? ErrorColor
            : _session.HasCommittedResult ? ResultColor
            : PreviewColor;
        ResultView.Content = _session.ResultRow();

        LblShiftIndicator.Text = _shiftActive ? "SHIFT" : "";
        LblHypIndicator.Text = _hypActive ? "HYP" : "";
        LblAngleMode.Text = _session.UseRadians ? "RAD" : "DEG";
        LblDisplayMode.Text = _session.ShowDecimal ? "D" : "S";
        BtnAngle.ButtonText = _session.UseRadians ? "RAD" : "DEG";

        // Show the modifier state on the keys: affected keys display the function a press will
        // perform, and the modifier keys themselves light up while latched.
        var modifier = (_shiftActive, _hypActive) switch
        {
            (true, true) => KeyModifier.ShiftHyp,
            (true, false) => KeyModifier.Shift,
            (false, true) => KeyModifier.Hyp,
            _ => KeyModifier.None,
        };
        foreach (var key in _keys) key.ActiveModifier = modifier;
        BtnShift.IsLatched = _shiftActive;
        BtnHyp.IsLatched = _hypActive;
    }

    private void ResetShift()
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
        UpdateDisplay();
    }

    private void OnDecimalClicked(object? sender, EventArgs e)
    {
        _session.DecimalPoint();
        UpdateDisplay();
    }

    private void OnOperatorClicked(object? sender, EventArgs e)
    {
        switch (GetButtonText(sender))
        {
            case "×": _session.Multiply(); break;
            case "÷": _session.Divide(); break;   // builds a stacked fraction
            case "−": _session.Subtract(); break;
            case "+": _session.Add(); break;
        }
        UpdateDisplay();
    }

    // ===== Clear, delete, equals, S⇔D =====

    private void OnClearClicked(object? sender, EventArgs e)
    {
        _session.Clear();
        ResetShift();
    }

    private void OnDeleteClicked(object? sender, EventArgs e)
    {
        _session.Delete();
        UpdateDisplay();
    }

    private void OnEqualsClicked(object? sender, EventArgs e)
    {
        _session.Evaluate();
        ResetShift();
    }

    private void OnToggleDisplayClicked(object? sender, EventArgs e)
    {
        _session.ToggleDisplayMode();
        ResetShift();
    }

    // ===== Cursor =====

    private void OnCursorLeft(object? sender, EventArgs e)
    {
        _session.Left();
        UpdateDisplay();
    }

    private void OnCursorRight(object? sender, EventArgs e)
    {
        _session.Right();
        UpdateDisplay();
    }

    // A tap on the expression moves the cursor to the nearest position, including into
    // fraction numerators, exponents and other boxes.
    private void OnCaretRequested(object? sender, Cursor cursor)
    {
        _session.SetCursor(cursor);
        UpdateDisplay();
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
        ResetShift();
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

    private void OnIntegralClicked(object? sender, EventArgs e)
    {
        _session.Integral();
        ResetShift();
    }

    private void OnPowerClicked(object? sender, EventArgs e)
    {
        _session.Power();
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

    private void OnNthRootClicked(object? sender, EventArgs e)
    {
        _session.NthRoot();
        ResetShift();
    }

    // nPr key; SHIFT gives nCr.
    private void OnNprClicked(object? sender, EventArgs e)
    {
        if (_shiftActive) _session.Combination(); else _session.Permutation();
        ResetShift();
    }

    private void OnAbsClicked(object? sender, EventArgs e)
    {
        _session.Abs();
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
        UpdateDisplay();
    }

    private void OnExpClicked(object? sender, EventArgs e)
    {
        _session.Exp10();
        UpdateDisplay();
    }

    private void OnAnsClicked(object? sender, EventArgs e)
    {
        _session.Ans();
        UpdateDisplay();
    }

    private void OnOpenParenClicked(object? sender, EventArgs e)
    {
        _session.OpenParen();
        UpdateDisplay();
    }

    private void OnCloseParenClicked(object? sender, EventArgs e)
    {
        _session.CloseParen();
        UpdateDisplay();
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
        UpdateDisplay();
    }
}
