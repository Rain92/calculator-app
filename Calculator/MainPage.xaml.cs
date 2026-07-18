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
    // The caret is an OVERLAY (a thin BoxView sitting on top of the expression label),
    // not a glyph in the text flow. That means blinking on/off changes only the overlay's
    // IsVisible — the label's glyphs and their widths never change, so nothing to the right
    // of the cursor shifts back and forth. The previous span-based carets (transparent-glyph
    // and emit-only-when-visible) both perturbed the text layout every blink.
    //
    // Positioning the overlay needs the pixel x-offset of the cursor within the label. MAUI's
    // FormattedString exposes no per-span geometry, so we keep a second, invisible label
    // (LblExpressionMeasure) carrying the same FormattedString and sum each span's measured
    // width up to the cursor index. The same measurement is reused to resolve tap-to-position:
    // a touch x is mapped to the token index whose cumulative width is the closest boundary.
    private const int BlinkIntervalMs = 500;
    private IDispatcherTimer? _blinkTimer;
    private bool _caretVisible = true;
    // Cached x-offsets of every token boundary in the current expression (device-independent
    // units). Recomputed every render in UpdateCaretOverlay; null/off when stale or before the
    // first layout pass. Reused by tap-to-position so a touch doesn't trigger a second measure.
    private List<double>? _tokenStartXs;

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
            // Dispatcher timers fire on the UI thread, so we can paint directly. The label
            // has already been laid out (the timer only ever starts after a prior layout pass),
            // so measurement succeeds on the first tick.
            UpdateCaretOverlay();
        };
        _blinkTimer.Start();
    }

    private void UpdateDisplay()
    {
        RenderExpression();

        LblShiftIndicator.Text = _shiftActive ? "SHIFT" : "";
        LblHypIndicator.Text = _hypActive ? "HYP" : "";
        LblMemIndicator.Text = _memory != 0 ? "M" : "";
        LblAngleMode.Text = _useRadians ? "RAD" : "DEG";
        TryLiveEvaluate();
        StartBlinkTimer();
        // Defer positioning until the new FormattedString has been laid out; otherwise the
        // label reports the previous text's geometry. Dispatcher.Post runs after the current
        // UI cycle, by which point the label is up to date.
        Dispatcher.Dispatch(UpdateCaretOverlay);
    }

    // Build the expression label as a FormattedString of token spans — no caret span, just the
    // real content. Empty-display tokens (invisible openers like "npr(") contribute nothing on
    // screen but keep the expr intact. The caret is drawn separately by UpdateCaretOverlay.
    private void RenderExpression()
    {
        var fs = new FormattedString();

        void AddSpan(string text, Color color, double fontSize = 22)
        {
            if (string.IsNullOrEmpty(text)) return;
            fs.Spans.Add(new Span { Text = text, TextColor = color, FontSize = fontSize });
        }

        var tokens = _input.Tokens;
        for (int i = 0; i < tokens.Count; i++)
        {
            var tok = tokens[i];
            AddSpan(GetTokenDisplayText(tok), GetTokenColor(tok), GetTokenFontSize(tok));
        }

        LblExpression.FormattedText = fs;
        LblExpressionMeasure.FormattedText = fs;
    }

    // Position and show/hide the caret overlay based on the current cursor index and blink
    // phase. Computed once per render (and on each blink tick) and cached in _tokenStartXs so a
    // tap can reuse the offsets without re-measuring. Safe to call before the label is laid out:
    // it just leaves the caret hidden until real geometry is available.
    private void UpdateCaretOverlay()
    {
        _tokenStartXs = MeasureTokenStarts();

        if (_tokenStartXs == null || LblExpression.Width <= 0 || !_caretVisible)
        {
            CaretOverlay.IsVisible = false;
            return;
        }

        int cursor = Math.Clamp(_input.Cursor, 0, _tokenStartXs.Count - 1);

        // The bar sits at the boundary between token (cursor-1) and token cursor — the x would
        // be the cumulative width of every token with a smaller index. MeasureTokenStarts hands
        // that boundary directly.
        double x = _tokenStartXs[cursor];

        // Snap inside the label so a caret at the very end still sits on the text line rather
        // than spilling past the right edge.
        double maxX = LblExpression.Width - CaretOverlay.WidthRequest;
        x = Math.Max(0, Math.Min(x, maxX < 0 ? 0 : maxX));

        // TranslationX is a render transform: it slides the bar without taking any space in the
        // text flow, so the glyphs never reflow to make room for the caret.
        CaretOverlay.TranslationX = x;
        CaretOverlay.IsVisible = true;
    }

    // Measure the x-offset of every token boundary within the expression label (index 0 is the
    // start, index n is the end, length n+1). Mapping is by TOKEN — not by Span — because some
    // tokens are invisible openers/closers (empty Display) and contribute no span, so span and
    // token indices would otherwise desync and place the caret at the wrong glyph. Measuring the
    // prefix up to each boundary reuses one FormattedString and lets the label's own
    // VisualElement.Measure do font-correct layout. Returns null if the label isn't laid out yet.
    private List<double>? MeasureTokenStarts()
    {
        var tokens = _input.Tokens;
        if (tokens.Count == 0) return [0];
        double width = LblExpressionMeasure.Width > 0 ? LblExpressionMeasure.Width : double.PositiveInfinity;

        var probe = LblExpressionMeasure;
        var orig = probe.FormattedText;
        var prefix = new FormattedString();
        try
        {
            var starts = new List<double>(tokens.Count + 1) { 0 };
            for (int i = 0; i < tokens.Count; i++)
            {
                AppendSpan(prefix, tokens[i]);
                probe.FormattedText = prefix;
                var size = probe.Measure(width, double.PositiveInfinity);
                if (size.Width < 0) return null;
                starts.Add(size.Width);
            }
            return starts;
        }
        finally
        {
            probe.FormattedText = orig;
        }
    }

    private static void AppendSpan(FormattedString fs, InputToken tok)
    {
        if (string.IsNullOrEmpty(tok.Display)) return;
        fs.Spans.Add(new Span { Text = GetTokenDisplayText(tok), TextColor = GetTokenColor(tok), FontSize = GetTokenFontSize(tok) });
    }

    // The text actually drawn for a token. MAUI's Span has no baseline offset (verified against
    // the installed Microsoft.Maui.Controls.dll: no Baseline/VerticalOffset/superscript member),
    // so a "superscript" degree can only be raised by drawing Unicode superscript glyphs (³, ⁻,
    // ⁽, ⁾, …) which sit intrinsically high in the glyph cell — the same trick the ³√ button and
    // the ⁿ√ label already use. Digit/sign/paren all have superscript variants; any unmapped
    // char (placeholder ▢, a future edge case) is left as-is. Must be used by BOTH the on-screen
    // build and the measure build so the caret's pixel offsets match what the user sees.
    private static string GetTokenDisplayText(InputToken tok)
    {
        if (!tok.Superscript) return tok.Display;
        if (string.IsNullOrEmpty(tok.Display)) return tok.Display;
        var sb = new System.Text.StringBuilder(tok.Display.Length);
        foreach (var c in tok.Display) sb.Append(ToSuperscript(c));
        return sb.ToString();
    }

    private static char ToSuperscript(char c) => c switch
    {
        '0' => '⁰', '1' => '¹', '2' => '²', '3' => '³', '4' => '⁴',
        '5' => '⁵', '6' => '⁶', '7' => '⁷', '8' => '⁸', '9' => '⁹',
        '+' => '⁺', '-' => '⁻', '(' => '⁽', ')' => '⁾', '=' => '⁼',
        _ => c,   // unmapped (placeholder ▢, etc.) — leave as-is
    };

    // Map a touch x (in LblExpression's coordinate space) to a token boundary index, so a tap
    // places the cursor at the boundary closest to the touch point. _tokenStartXs[k] is the x of
    // the gap before token k (length n+1). If measurement is stale, keep the current cursor.
    private int TokenIndexAtX(double x)
    {
        if (_tokenStartXs == null || _tokenStartXs.Count <= 1) return _input.Cursor;
        int best = 0;
        double bestDist = double.MaxValue;
        for (int i = 0; i < _tokenStartXs.Count; i++)
        {
            double d = Math.Abs(_tokenStartXs[i] - x);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    // Color used to draw a particular token. Placeholder (empty-input) boxes are dimmed so
    // the user can tell them apart from real input.
    private static Color GetTokenColor(InputToken token)
    {
        if (token.IsPlaceholder) return Color.FromArgb("#9AA8A0");
        return Color.FromArgb("#2A2A2A");
    }

    // A Subscript token (log base) renders as a smaller font on the shared baseline — Span has
    // no baseline offset, so "subscript" is just a small glyph sitting low (it reads as a
    // subscript). A Superscript token (root degree) is NOT shrunk: its glyphs are swapped to
    // Unicode superscript form in GetTokenDisplayText, which draw intrinsically high, so it stays
    // full size and reads raised/upper like a real root index.
    private static double GetTokenFontSize(InputToken token)
    {
        if (token.Subscript) return 14;
        return 22;
    }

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

    // Pressing/tapping the expression line moves the cursor to the touched position rather than
    // just to the end. We use PointerGestureRecognizer.PointerPressed (not Tap) because MAUI's
    // TapGestureRecognizer.Tapped gives a TappedEventArgs with NO position, whereas
    // PointerEventArgs.GetPosition(LblExpression) returns the touch point relative to the label
    // itself — no manual coordinate conversion needed. Then TokenIndexAtX maps that x to the
    // nearest token boundary using the cached boundary offsets.
    private void OnExpressionPointerPressed(object sender, PointerEventArgs e)
    {
        var point = e.GetPosition(LblExpression);
        double x = point?.X ?? 0;

        // Move the cursor to the nearest boundary, refresh the measurement for this layout,
        // then reposition the overlay.
        _input.SetCursor(TokenIndexAtX(x));
        _tokenStartXs = MeasureTokenStarts();
        UpdateCaretOverlay();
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
