namespace Calculator.Core;

/// <summary>
/// The UI-independent input model: a list of <see cref="InputToken"/>s plus a cursor
/// index. Each token carries its Display AND Expr text atomically, so the two never
/// drift (e.g. display "log(" ↔ expr "log10(", "×10^" ↔ "E"). The evaluatable string is
/// always rebuilt from the tokens on demand via <see cref="Expression"/>.
///
/// This is pure-ish state (no MAUI types) so a unit test can drive the exact button
/// flow — including the logₐx / ⁿ√ placeholder-box behaviour — without a UI thread.
/// </summary>
public sealed class CalculatorInput
{
    private readonly List<InputToken> _tokens = new();
    // Cursor position as a token index, range [0 .. _tokens.Count]. It sits BETWEEN
    // tokens: 0 = before everything, Count = after everything.
    private int _cursor;
    private double _answer;
    private bool _newCalculation;

    /// <summary>The evaluatable expression, always reconstructed from the tokens, never mutated directly.</summary>
    public string Expression
    {
        get
        {
            var expr = new System.Text.StringBuilder();
            foreach (var t in _tokens)
                expr.Append(t.Expr);
            return expr.ToString();
        }
    }

    public IReadOnlyList<InputToken> Tokens => _tokens;
    public int Cursor => _cursor;
    public double Answer => _answer;
    public bool IsEmpty => _tokens.Count == 0;

    /// <summary>
    /// Insert a new input token at the current cursor position and advance the cursor
    /// past it. <paramref name="exprText"/> is the evaluatable form; <paramref name="displayText"/>
    /// (if given) is what the user sees. Each digit/"." is its own token so the cursor
    /// steps character-by-character through numbers; multi-character inputs like "sin(" /
    /// "×10^" / "Ans" are single atomic tokens (Delete removes them whole), which is what
    /// makes mid-expression editing predictable.
    /// </summary>
    public void Append(string exprText, string? displayText = null)
    {
        if (_newCalculation)
        {
            _tokens.Clear();
            _cursor = 0;
            _newCalculation = false;
        }

        // "Type into a box": typing while the cursor is next to an unfilled placeholder
        // fills it — the box is dropped so the typed value REPLACES it rather than landing
        // beside a stray ▢. This covers both directions:
        //   • box just BEHIND the cursor (filling right-to-left, e.g. jumping back into the
        //     n-box): remove tokens[cursor-1], step the cursor back so the typed value lands
        //     in the box's slot (otherwise it ends up after a separator → "logₐ(,2)").
        //   • box just AHEAD of the cursor (the usual left-to-right fill, e.g. logₐx → 3 →
        //     ▶ → 5): remove tokens[cursor]; the typed value takes the box's place, so there
        //     is no leftover ▢ trailing the value (was "log3(5▢)", now "log3(5)").
        // The typed token inherits the Subscript flag of whatever it's replacing/continuing
        // — either the consumed placeholder box, or (for run-on digits like the 2nd digit of a
        // multi-digit base "12") the subscript token sitting just behind the cursor. This keeps
        // a whole multi-digit base rendering small across every digit. (Real input only —
        // InsertTemplate inserts placeholders directly and must not trigger this.)
        int boxIndex = -1;
        if (_cursor > 0 && _tokens[_cursor - 1].IsPlaceholder) boxIndex = _cursor - 1;
        else if (_cursor < _tokens.Count && _tokens[_cursor].IsPlaceholder) boxIndex = _cursor;

        // Consume a box first (if any) so the "behind" check below can't see the box we just
        // replaced — it should see the value that filled the previous digit, or the box's
        // neighbour, to decide whether this digit continues a script run. Capture BOTH script
        // flags before removal, since the box token is about to leave the list.
        bool boxWasSubscript = boxIndex >= 0 && _tokens[boxIndex].Subscript;
        bool boxWasSuperscript = boxIndex >= 0 && _tokens[boxIndex].Superscript;
        if (boxIndex >= 0)
        {
            _tokens.RemoveAt(boxIndex);
            if (boxIndex < _cursor) _cursor--;
        }

        // Continue a subscript/superscript run if the token now immediately behind the cursor is
        // itself a subscript-or-superscript digit (e.g. typing "6" after "1" in a multi-digit base
        // "12", or "6" after "3" in a two-digit root degree "36"), OR the box we just ate carried
        // that same script flag (the first digit of that run). Exactly one of the two flags is set
        // at a time, so a run stays all-subscript (log base, low) or all-superscript (root degree,
        // high) and never crosses over.
        bool subscript = boxWasSubscript ||
                         (_cursor > 0 && _tokens[_cursor - 1].Subscript && !_tokens[_cursor - 1].IsPlaceholder);
        bool superscript = boxWasSuperscript ||
                           (_cursor > 0 && _tokens[_cursor - 1].Superscript && !_tokens[_cursor - 1].IsPlaceholder);

        string display = displayText ?? exprText;
        _tokens.Insert(_cursor, new InputToken(display, exprText, Subscript: subscript, Superscript: superscript));
        _cursor++;
    }

    /// <summary>
    /// Insert a full multi-token template (e.g. the logₐx or ⁿ√ template) at the cursor
    /// and place the cursor just AFTER the first placeholder, so the next typed value
    /// fills that box. The caller supplies the entire token sequence; this replaces the
    /// old comma-building InsertTemplate body, which was tied to one specific "P , P , P"
    /// shape and could not express the new separator-token syntax.
    /// </summary>
    public void InsertTemplate(IReadOnlyList<InputToken> template, int firstPlaceholderIndex)
    {
        if (_newCalculation)
        {
            _tokens.Clear();
            _cursor = 0;
            _newCalculation = false;
        }

        int insertAt = _cursor;
        foreach (var tok in template)
            _tokens.Insert(insertAt++, tok);

        // Cursor sits just AFTER the first placeholder, so the next typed value fills box 1.
        _cursor = _cursor + firstPlaceholderIndex + 1;
    }

    /// <summary>
    /// logₐx template. Display reads "log▢(▢)" and fills to e.g. "log2(8)". The trick: a
    /// SEPARATOR token whose Display is "(" but whose Expr is "," — so the comma survives
    /// in the evaluatable string (the parser is unchanged) yet is invisible on screen.
    /// The base box is Subscript so it sits small/low where the subscript ₐ used to.
    /// Resulting expr: "logbase(base,value)".
    /// </summary>
    public void InsertLogBaseTemplate()
    {
        var template = new InputToken[]
        {
            new("log", "logbase("),
            new("▢", "", IsPlaceholder: true, Subscript: true),
            new("(", ","),                  // display "(", expr "," — the hidden comma
            new("▢", "", IsPlaceholder: true),
            new(")", ")"),
        };
        InsertTemplate(template, firstPlaceholderIndex: 1);
    }

    /// <summary>
    /// ⁿ√ template. Display reads "▢√(▢)" and fills to e.g. "³√(8)". The degree box sits
    /// BEFORE the "√", but the evaluator needs "nthroot(" first — display order and expr
    /// order disagree, so the opening escapes onto an INVISIBLE leading token: empty
    /// Display, non-empty Expr. (Rendering skips empty-display tokens; reconstruction
    /// appends Expr regardless — both already supported.) The degree box is Superscript
    /// so it renders raised/upper (a real root index sits high, as ⁿ√ already implies),
    /// NOT low like a log subscript base — that was the "n is centered instead of upper"
    /// rendering bug. The render layer maps superscript digits to Unicode superscript
    /// glyphs so they draw high even though MAUI's Span has no baseline offset.
    /// Resulting expr: "nthroot(degree,value)".
    /// </summary>
    public void InsertNthRootTemplate()
    {
        var template = new InputToken[]
        {
            new("", "nthroot("),            // invisible open (empty display, expr escapes forward)
            new("▢", "", IsPlaceholder: true, Superscript: true),
            // The "√(" cosmetic and the hidden comma fuse into ONE token, so degree → value
            // is exactly one CursorRight (a single separator token between the two boxes, as in log).
            new("√(", ","),                 // display "√(", expr "," — cosmetic + hidden comma
            new("▢", "", IsPlaceholder: true),
            new(")", ")"),
        };
        InsertTemplate(template, firstPlaceholderIndex: 1);
    }

    /// <summary>
    /// nPr / nCr template. Reuses the logₐx / ⁿ√ machinery: an invisible opener whose Expr
    /// is the function name + '(', a hidden-comma separator token (display "P("/"C(", expr ",")
    /// and two placeholder boxes. Resulting expr: "npr(n,r)" / "ncr(n,r)".
    ///
    /// The closing ')' is IMPLICIT: it lives on an invisible trailing token (empty Display,
    /// expr ")") so the screen reads "▢P(▢)" / "8P(▢)" with no visible bracket — the bracket
    /// still closes the expr at eval time. (Opener/closer both invisible, exactly like the
    /// ⁿ√ opener already escapes forward.)
    ///
    /// Pre-fill: if there is a non-empty expression to the LEFT of the cursor, it becomes the
    /// pre-filled <c>n</c> argument — the opener wraps the existing tokens, then the separator,
    /// r-box and closer are appended after the left span. Direct cursor move from the r-box
    /// left into the n-box is one CursorLeft (single separator token between them, as in log).
    /// Empty left side → plain two-box template ▢P(▢) with the cursor in the n box.
    /// </summary>
    public void InsertPermutationOrCombination(string funcExpr, string separatorDisplay)
    {
        if (_newCalculation)
        {
            _tokens.Clear();
            _cursor = 0;
            _newCalculation = false;
        }

        // Pre-fill: cursor at the end with existing tokens → wrap the whole left span as the
        // pre-filled `n`. We only do this when the cursor is at the very end so tokens after the
        // cursor (mid-expression edits) are never orphaned. Opener (invisible display, expr
        // escapes forward) goes before [0]; the separator, r-box and closer go at _cursor
        // (right after the wrapped `n` span). Cursor lands just after the r-box.
        if (_cursor > 0 && _cursor == _tokens.Count)
        {
            _tokens.Insert(0, new InputToken("", funcExpr + "("));
            // Cursor now points one past where it did; the wrapped `n` span ends at _cursor.
            _tokens.Insert(_cursor + 1, new InputToken(separatorDisplay, ","));
            _tokens.Insert(_cursor + 2, new InputToken("▢", "", IsPlaceholder: true));
            _tokens.Insert(_cursor + 3, new InputToken("", ")"));   // invisible closer
            // Cursor sits just after the r-box so the next typed value fills `r`.
            _cursor = _cursor + 3;
            return;
        }

        // Empty left side: contiguous two-box template, cursor in the n box (as in logₐx).
        var template = new InputToken[]
        {
            new("", funcExpr + "("),            // invisible open
            new("▢", "", IsPlaceholder: true),
            new(separatorDisplay, ","),         // display "P("/"C(", expr "," — hidden comma
            new("▢", "", IsPlaceholder: true),
            new("", ")"),                        // invisible closer — ')' is implicit on screen
        };
        InsertTemplate(template, firstPlaceholderIndex: 1);
    }

    /// <summary>nPr template: display ▢P▢, expr npr(n,r). The "P" is the visible separator token.</summary>
    public void InsertNprTemplate() => InsertPermutationOrCombination("npr", "P");

    /// <summary>nCr template: display ▢C▢, expr ncr(n,r). The "C" is the visible separator token.</summary>
    public void InsertNcrTemplate() => InsertPermutationOrCombination("ncr", "C");
    public void Delete()
    {
        if (_cursor <= 0 || _tokens.Count == 0) return;
        _tokens.RemoveAt(_cursor - 1);
        _cursor--;
    }

    public void Clear()
    {
        _tokens.Clear();
        _cursor = 0;
        _newCalculation = false;
    }

    /// <summary>Move the insertion point one token left.</summary>
    public void CursorLeft()
    {
        if (_cursor > 0)
            _cursor--;
    }

    /// <summary>Move the insertion point one token right.</summary>
    public void CursorRight()
    {
        if (_cursor < _tokens.Count)
            _cursor++;
    }

    /// <summary>Jump the cursor to the end (tapping the expression line).</summary>
    public void CursorToEnd()
    {
        _cursor = _tokens.Count;
    }

    /// <summary>
    /// Set the cursor to an absolute token index, clamped to [0 .. Count]. Used by
    /// tap-to-position: the user taps at a pixel offset, the UI maps that to the nearest
    /// token boundary, and SetCursor lands the insertion point there.
    /// </summary>
    public void SetCursor(int index)
    {
        _cursor = Math.Clamp(index, 0, _tokens.Count);
    }

    /// <summary>
    /// Insert an "Ans" atomic token: display "Ans", expr = the last committed answer value.
    /// Clears the input first if a fresh result was just shown.
    /// </summary>
    public void InputAns()
    {
        if (_newCalculation)
        {
            _tokens.Clear();
            _cursor = 0;
            _newCalculation = false;
        }
        Append(_answer.ToString("G15"), "Ans");
    }

    /// <summary>
    /// Handle an operator press right after a result: seed the input with the last answer
    /// (display via FormatNumber, expr via G15) so "6 =" then "+" continues as "Ans + ...".
    /// For non-continuation this is a plain Append. <paramref name="exprOp"/> is the
    /// evaluatable operator (e.g. "*"), <paramref name="dispOp"/> the display glyph (e.g. "×").
    /// </summary>
    public void InputOperator(string exprOp, string dispOp)
    {
        if (_newCalculation)
        {
            _tokens.Clear();
            _tokens.Add(new InputToken(FormatAnswer(_answer), _answer.ToString("G15")));
            _cursor = 1;
            _newCalculation = false;
        }
        Append(exprOp, dispOp);
    }

    /// <summary>Record a freshly-evaluated answer and mark the input as "new calculation".</summary>
    public void CommitResult(double result)
    {
        _answer = result;
        _newCalculation = true;
    }

    // Display text for an answer seed, matching the app's footer result formatting.
    private static string FormatAnswer(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "Math ERROR";
        double rounded = CalculatorEvaluator.RoundResult(value);
        if (rounded == 0) return "0";
        if (Math.Abs(rounded) < 1e15 && Math.Abs(rounded) > 1e-10 && rounded == Math.Truncate(rounded))
            return ((long)rounded).ToString();
        return rounded.ToString("G10");
    }
}

/// <summary>
/// One atomic piece of calculator input: its visible text and the matching evaluatable
/// text (e.g. Display "log(" ↔ Expr "log10("). Stored together so a cursor can insert
/// and remove input at any position without the two strings drifting out of sync.
/// A placeholder (IsPlaceholder) is an empty input "box" rendered as ▢ in the template of
/// a multi-argument function; typing while the cursor is next to it fills/replaces it.
/// A Subscript token renders small/low — used for the base in log▢(▢). A Superscript token
/// renders raised/high — used for the degree in ▢√(▢) (a real root index sits high, like ⁿ√).
/// The render layer implements each with its own glyph strategy: subscript → small font on the
/// shared baseline (MAUI's Span has no baseline offset); superscript → Unicode superscript
/// glyphs (³, ⁻¹, …) which draw intrinsically high at normal size.
/// </summary>
public sealed record InputToken(string Display, string Expr, bool IsPlaceholder = false, bool Subscript = false, bool Superscript = false);
