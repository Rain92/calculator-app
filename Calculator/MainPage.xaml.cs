using Calculator.Core;

namespace Calculator;

public partial class MainPage : ContentPage
{
    private readonly CalculatorInput _input = new();
    private double _answer;
    private double _memory;
    private bool _shiftActive;
    private bool _hypActive;
    private bool _useRadians = true;

    // ===== Display =====
    // Blinking caret (~2 Hz). The caret glyph "▏" is ALWAYS present at the cursor position;
    // only its color toggles between CaretColor (on) and transparent (off). Keeping the glyph
    // in the flow at all times keeps its width constant across the blink cycle, so nothing to
    // the right of the cursor shifts back and forth — the emit-only-when-visible variant added
    // the glyph on the on-half and dropped it on the off-half, which made the entire right side
    // oscillate at 2 Hz. The tradeoff is a constant, thinnest-practical caret footprint at the
    // cursor, which is also how a real text caret behaves, so it reads fine.
    private static readonly Color CaretColor = Color.FromArgb("#2A2A2A");
    private static readonly Color CaretHidden = Color.FromArgb("#00000000");
    private const int BlinkIntervalMs = 500;
    private IDispatcherTimer? _blinkTimer;
    private bool _caretVisible = true;

    public MainPage()
    {
        InitializeComponent();
        UpdateDisplay();
    }

    private void StartBlinkTimer()
    {
        if (_blinkTimer != null) return;
        _blinkTimer = Dispatcher.CreateTimer();
        _blinkTimer.Interval = TimeSpan.FromMilliseconds(BlinkIntervalMs);
        _blinkTimer.Tick += (_, _) =>
        {
            _caretVisible = !_caretVisible;
            // Dispatcher timers fire on the UI thread, so we can paint directly.
            RenderExpressionWithCaret();
        };
        _blinkTimer.Start();
    }

    private void UpdateDisplay()
    {
        RenderExpressionWithCaret();

        LblShiftIndicator.Text = _shiftActive ? "SHIFT" : "";
        LblHypIndicator.Text = _hypActive ? "HYP" : "";
        LblMemIndicator.Text = _memory != 0 ? "M" : "";
        LblAngleMode.Text = _useRadians ? "RAD" : "DEG";
        TryLiveEvaluate();
        StartBlinkTimer();
    }

    // Build the expression label as a FormattedString: token text + (when visible) a caret
    // span at the cursor position. Empty-display tokens (invisible openers like "npr(")
    // contribute nothing on screen but keep the expr intact.
    private void RenderExpressionWithCaret()
    {
        var fs = new FormattedString();

        void AddSpan(string text, Color color, double fontSize = 22)
        {
            if (string.IsNullOrEmpty(text)) return;
            fs.Spans.Add(new Span { Text = text, TextColor = color, FontSize = fontSize });
        }

        var tokens = _input.Tokens;
        var caretColor = _caretVisible ? CaretColor : CaretHidden;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (i == _input.Cursor) AddSpan("▏", caretColor);
            var tok = tokens[i];
            AddSpan(tok.Display, GetTokenColor(tok), GetTokenFontSize(tok));
        }
        if (_input.Cursor == tokens.Count) AddSpan("▏", caretColor);

        LblExpression.FormattedText = fs;
    }

    // Color used to draw a particular token. Placeholder (empty-input) boxes are dimmed so
    // the user can tell them apart from real input.
    private static Color GetTokenColor(InputToken token)
    {
        if (token.IsPlaceholder) return Color.FromArgb("#9AA8A0");
        return Color.FromArgb("#2A2A2A");
    }

    // Base/degree tokens render small (a subscript-styled box) — a Span has no baseline
    // offset, so "subscript" here means a smaller font whose glyph sits low on the shared
    // baseline. It reads as a subscript.
    private static double GetTokenFontSize(InputToken token) => token.Subscript ? 14 : 22;

    private void TryLiveEvaluate()
    {
        string expr = _input.Expression;
        if (string.IsNullOrWhiteSpace(expr))
        {
            LblResult.Text = "0";
            LblResult.TextColor = Color.FromArgb("#555555");
            return;
        }

        try
        {
            var result = CalculatorEvaluator.EvaluateExpression(expr, _useRadians);
            if (!double.IsNaN(result) && !double.IsInfinity(result))
            {
                LblResult.Text = CalculatorEvaluator.FormatNumber(result);
                LblResult.TextColor = Color.FromArgb("#555555");
            }
            else
            {
                LblResult.Text = "";
            }
        }
        catch
        {
            // Expression is incomplete - don't show error while typing
        }
    }

    private void ResetShift()
    {
        _shiftActive = false;
        _hypActive = false;
        UpdateDisplay();
    }

    // ===== Number and Decimal =====
    private void OnNumberClicked(object sender, EventArgs e)
    {
        _input.Append(GetButtonText(sender));
        UpdateDisplay();
    }

    private static string GetButtonText(object sender)
    {
        if (sender is Controls.CalcButton cb) return cb.ButtonText;
        if (sender is Button b) return b.Text;
        return "";
    }

    private void OnDecimalClicked(object sender, EventArgs e)
    {
        _input.Append(".");
        UpdateDisplay();
    }

    // ===== Operators =====
    private void OnOperatorClicked(object sender, EventArgs e)
    {
        string op = GetButtonText(sender);
        (string exprOp, string dispOp) = op switch
        {
            "×" => ("*", "×"),
            "÷" => ("/", "÷"),
            "−" => ("-", "−"),
            "+" => ("+", "+"),
            _ => (op, op)
        };
        _input.InputOperator(exprOp, dispOp);
        UpdateDisplay();
    }

    // ===== Clear and Delete =====
    private void OnClearClicked(object sender, EventArgs e)
    {
        _input.Clear();
        LblResult.Text = "0";
        LblResult.TextColor = Color.FromArgb("#555555");
        UpdateDisplay();
    }

    private void OnDeleteClicked(object sender, EventArgs e)
    {
        _input.Delete();
        UpdateDisplay();
    }

    // ===== Equals / Evaluate =====
    private void OnEqualsClicked(object sender, EventArgs e)
    {
        try
        {
            var result = CalculatorEvaluator.EvaluateExpression(_input.Expression, _useRadians);
            _answer = result;
            _input.CommitResult(result);
            LblResult.Text = CalculatorEvaluator.FormatNumber(result);
            LblResult.TextColor = Color.FromArgb("#111111");
        }
        catch
        {
            LblResult.Text = "Math ERROR";
            LblResult.TextColor = Color.FromArgb("#CC0000");
        }
        ResetShift();
    }

    // ===== Cursor control (touch) =====
    private void OnCursorLeft(object sender, EventArgs e)
    {
        _input.CursorLeft();
        UpdateDisplay();
    }

    private void OnCursorRight(object sender, EventArgs e)
    {
        _input.CursorRight();
        UpdateDisplay();
    }

    // Tapping the expression line moves the cursor to the end — a quick way to jump back
    // to appending after moving the cursor around. (Positional tap-to-character is not
    // reliable on a non-editable Label across platforms, so we don't claim it.)
    private void OnExpressionTapped(object sender, TappedEventArgs e)
    {
        _input.CursorToEnd();
        UpdateDisplay();
    }

    // ===== Scientific Functions =====
    private void OnSinClicked(object sender, EventArgs e)
    {
        if (_shiftActive && _hypActive)
            _input.Append("asinh(", "sinh⁻¹(");
        else if (_shiftActive)
            _input.Append("asin(", "sin⁻¹(");
        else if (_hypActive)
            _input.Append("sinh(", "sinh(");
        else
            _input.Append("sin(", "sin(");
        ResetShift();
    }

    private void OnCosClicked(object sender, EventArgs e)
    {
        if (_shiftActive && _hypActive)
            _input.Append("acosh(", "cosh⁻¹(");
        else if (_shiftActive)
            _input.Append("acos(", "cos⁻¹(");
        else if (_hypActive)
            _input.Append("cosh(", "cosh(");
        else
            _input.Append("cos(", "cos(");
        ResetShift();
    }

    private void OnTanClicked(object sender, EventArgs e)
    {
        if (_shiftActive && _hypActive)
            _input.Append("atanh(", "tanh⁻¹(");
        else if (_shiftActive)
            _input.Append("atan(", "tan⁻¹(");
        else if (_hypActive)
            _input.Append("tanh(", "tanh(");
        else
            _input.Append("tan(", "tan(");
        ResetShift();
    }

    private void OnLogClicked(object sender, EventArgs e)
    {
        if (_shiftActive)
            _input.Append("10^(", "10^(");
        else
            _input.Append("log10(", "log(");
        ResetShift();
    }

    private void OnLnClicked(object sender, EventArgs e)
    {
        if (_shiftActive)
            _input.Append("exp(", "eˣ(");
        else
            _input.Append("ln(", "ln(");
        ResetShift();
    }

    private void OnSqrtClicked(object sender, EventArgs e)
    {
        if (_shiftActive)
            _input.Append("cbrt(", "³√(");
        else
            _input.Append("sqrt(", "√(");
        ResetShift();
    }

    private void OnSquareClicked(object sender, EventArgs e)
    {
        _input.Append("^2", "²");
        ResetShift();
    }

    // x³ now has its own button (SHIFT is no longer needed to reach it).
    private void OnCubeClicked(object sender, EventArgs e)
    {
        _input.Append("^3", "³");
        ResetShift();
    }

    private void OnPowerClicked(object sender, EventArgs e)
    {
        _input.Append("^(", "^(");
        ResetShift();
    }

    // SHIFT turns x⁻¹ into x! (factorial, handled by CalculatorEvaluator.ProcessFactorials);
    // the default is the reciprocal ⁻¹.
    private void OnInverseClicked(object sender, EventArgs e)
    {
        if (_shiftActive)
            _input.Append("!", "!");
        else
            _input.Append("^(-1)", "⁻¹");
        ResetShift();
    }

    private void OnLogBaseClicked(object sender, EventArgs e)
    {
        // log▢(▢): a base box where the subscript ₐ used to be, then a value box. The
        // separator token hides the comma from the display while keeping it in the eval
        // string. See CalculatorInput.InsertLogBaseTemplate.
        _input.InsertLogBaseTemplate();
        ResetShift();
    }

    private void OnNthRootClicked(object sender, EventArgs e)
    {
        // ▢√(▢): a degree box where the ⁿ used to be, then a value box. The opening and
        // comma hide in invisible / separator tokens. See CalculatorInput.InsertNthRootTemplate.
        _input.InsertNthRootTemplate();
        ResetShift();
    }

    // nPr / nCr share the logₐx two-box template machinery. A previous entry to the left of
    // the cursor becomes the `n` argument; otherwise an empty ▢P(▢)/▢C(▢) template is inserted.
    // See CalculatorInput.InsertPermutationOrCombination.
    private void OnNprClicked(object sender, EventArgs e)
    {
        _input.InsertNprTemplate();
        ResetShift();
    }

    private void OnNcrClicked(object sender, EventArgs e)
    {
        _input.InsertNcrTemplate();
        ResetShift();
    }

    // ===== Constants =====
    private void OnPiClicked(object sender, EventArgs e)
    {
        _input.Append("π", "π");
        UpdateDisplay();
    }

    private void OnEulerClicked(object sender, EventArgs e)
    {
        _input.Append("ℯ", "e");
        UpdateDisplay();
    }

    // ===== Special =====
    private void OnExpClicked(object sender, EventArgs e)
    {
        _input.Append("E", "×10^");
        UpdateDisplay();
    }

    private void OnAnsClicked(object sender, EventArgs e)
    {
        _input.InputAns();
        UpdateDisplay();
    }

    // ===== Parentheses =====
    private void OnOpenParenClicked(object sender, EventArgs e)
    {
        _input.Append("(");
        UpdateDisplay();
    }

    private void OnCloseParenClicked(object sender, EventArgs e)
    {
        _input.Append(")");
        UpdateDisplay();
    }

    // ===== Mode Controls =====
    private void OnShiftClicked(object sender, EventArgs e)
    {
        _shiftActive = !_shiftActive;
        UpdateDisplay();
    }

    private void OnHypClicked(object sender, EventArgs e)
    {
        _hypActive = !_hypActive;
        UpdateDisplay();
    }

    private void OnModeClicked(object sender, EventArgs e)
    {
        _useRadians = !_useRadians;
        UpdateDisplay();
    }
}
