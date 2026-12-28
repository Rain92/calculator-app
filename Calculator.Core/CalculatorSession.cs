using Calculator.Core.Display;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;
using Calculator.Core.Symbolic;

namespace Calculator.Core;

/// <summary>
/// The calculator's UI-independent controller: owns the editor, the angle mode, the last answer
/// and the S⇔D display mode, and maps every key of the keypad to an edit. The page only wires
/// buttons to these methods and renders <see cref="Editor"/> and <see cref="ResultRow"/>.
/// </summary>
public sealed partial class CalculatorSession
{
    private bool _fresh; // a result was just shown; the next key starts a new expression

    // Replay history: every evaluated expression, oldest first. _historyCursor == _history.Count
    // is the live position; _draft holds what was being typed when the user stepped back.
    private const int MaxHistory = 50;
    private readonly List<MathRow> _history = new();
    private int _historyCursor;
    private MathRow? _draft;

    public MathEditor Editor { get; } = new();

    /// <summary>
    /// The angle unit. Switching it recalculates a result that is open for editing; a finished
    /// result stays what it was until it is re-opened. An error belongs to the unit it occurred in
    /// — tan(90) has a value in radians — so it does not outlast the switch either.
    /// </summary>
    public bool UseRadians
    {
        get => _useRadians;
        set
        {
            if (_useRadians == value) return;
            _useRadians = value;
            if (_fresh) return;
            Error = null;
            RecalculateForAngleUnit();
        }
    }

    private bool _useRadians = true;

    // What the result on screen was calculated with, so that it can be calculated again.
    private bool _resultUsedRadians;
    private Value _resultUsedAnswer = Value.Zero;

    /// <summary>A result together with everything needed to put it back on screen.</summary>
    private sealed record Outcome(
        Value? Result, MathRow? Symbolic, MathRow? ConstantForm, Value Answer, bool UsedRadians, Value UsedAnswer);

    // The result that recalculating for the other angle unit turned into an error. The expression
    // has not changed, so switching back has to bring it back.
    private Outcome? _lostToAngleUnit;

    /// <summary>
    /// The display mode, D (decimal) when true and S (symbolic) when false. Like the angle unit
    /// it is a sticky setting: S⇔D flips it for the result on screen, the live preview and every
    /// following result, until it is toggled again. Settable so the app can restore the mode
    /// the user left it in.
    /// </summary>
    public bool ShowDecimal { get; set; }

    /// <summary>The last committed answer (Ans), set by "=" and AC. Zero before the first one.</summary>
    public Value Answer { get; private set; } = Value.Zero;

    /// <summary>The committed result currently on screen, or null while editing.</summary>
    public Value? Result { get; private set; }

    /// <summary>
    /// The committed result when it is an expression in X rather than a number — what d/dX with
    /// an empty point box produces. Mutually exclusive with <see cref="Result"/>.
    /// </summary>
    private MathRow? _symbolicResult;

    /// <summary>
    /// What S mode shows for a <see cref="Result"/> that symbolic calculus arrived at in closed form
    /// but that is no exact number here: the derivative of ℯX is ℯ, and only D mode turns it into
    /// 2.718281828. Null when the value itself says it best.
    /// </summary>
    private MathRow? _constantForm;

    /// <summary>True when the result on screen is symbolic; S⇔D has nothing to convert then.</summary>
    public bool HasSymbolicResult => _symbolicResult is not null;

    public string? Error { get; private set; }
    public bool HasCommittedResult => Result is not null || _symbolicResult is not null;

    /// <summary>True while an expression is being typed or navigated — only then does the caret blink.</summary>
    public bool IsEditing => !_fresh;

    // ----- entry -----

    private void BeginInput(bool continuesAnswer)
    {
        Error = null;
        var symbolic = _symbolicResult;
        DropResult();    // any insertion invalidates the number on screen
        if (!_fresh) return;
        _fresh = false;
        Editor.Clear();
        if (!continuesAnswer) return;
        if (symbolic is null)
        {
            Editor.Insert(SymbolNode.Ans());
            return;
        }
        // An operator after a symbolic result continues from the expression, not from Ans — Ans
        // still holds the last *number*, which has nothing to do with the derivative on screen.
        // The brackets stop "2X" followed by x² from meaning 2X² instead of (2X)².
        Editor.Insert(SymbolNode.Operator(SymbolKind.OpenParen));
        foreach (var node in symbolic.Items) Editor.Insert(node.Clone());
        Editor.Insert(SymbolNode.Operator(SymbolKind.CloseParen));
    }

    /// <summary>Forgets the result on screen because the expression it belongs to is no longer there.</summary>
    private void DropResult()
    {
        Result = null;
        _symbolicResult = null;
        _constantForm = null;
        _lostToAngleUnit = null;
    }

    public void Digit(char c) { BeginInput(false); Editor.Insert(SymbolNode.Digit(c)); }
    public void DecimalPoint() { BeginInput(false); Editor.Insert(SymbolNode.Point()); }
    public void Pi() { BeginInput(false); Editor.Insert(SymbolNode.Pi()); }
    public void Euler() { BeginInput(false); Editor.Insert(SymbolNode.Euler()); }
    public void Ans() { BeginInput(false); Editor.Insert(SymbolNode.Ans()); }
    /// <summary>The integration variable X (SHIFT + π).</summary>
    public void Variable() { BeginInput(false); Editor.Insert(SymbolNode.Variable()); }
    public void OpenParen() { BeginInput(false); Editor.Insert(SymbolNode.Operator(SymbolKind.OpenParen)); }
    public void CloseParen() { BeginInput(false); Editor.Insert(SymbolNode.Operator(SymbolKind.CloseParen)); }
    public void Function(FunctionKind function) { BeginInput(false); Editor.Insert(SymbolNode.Func(function)); }

    public void Add() => BinaryOperator(SymbolKind.Plus);
    public void Subtract() => BinaryOperator(SymbolKind.Minus);
    public void Multiply() => BinaryOperator(SymbolKind.Times);
    public void Permutation() => BinaryOperator(SymbolKind.Permutation);
    public void Combination() => BinaryOperator(SymbolKind.Combination);

    private void BinaryOperator(SymbolKind kind)
    {
        BeginInput(true);
        Editor.Insert(SymbolNode.Operator(kind));
    }

    /// <summary>÷: the inline division operator.</summary>
    public void Divide() => BinaryOperator(SymbolKind.Divide);

    /// <summary>
    /// The fraction key: builds a stacked fraction. The operand on the left becomes the numerator
    /// and the cursor lands in the denominator; with nothing suitable on the left an empty ▢/▢
    /// template is inserted with the cursor in the numerator (see <see cref="MathEditor.InsertFraction"/>).
    /// </summary>
    public void Fraction()
    {
        BeginInput(true);
        Editor.InsertFraction();
    }

    /// <summary>Postfix %: x% = x/100.</summary>
    public void Percent()
    {
        BeginInput(true);
        Editor.Insert(SymbolNode.Operator(SymbolKind.Percent));
    }

    /// <summary>Σ: cursor starts in the body; ▶ moves to the lower bound (X=…) and then the upper bound.</summary>
    public void Sum() => InsertSum(isProduct: false);

    /// <summary>Π, the SHIFT function of Σ.</summary>
    public void Product() => InsertSum(isProduct: true);

    private void InsertSum(bool isProduct)
    {
        BeginInput(false);
        var sum = new SumNode(isProduct);
        Editor.InsertTemplate(sum, sum.Body);
    }

    /// <summary>d/dx: cursor starts in the body; ▶ moves to the point X=….</summary>
    public void Derivative()
    {
        BeginInput(false);
        var d = new DerivativeNode();
        Editor.InsertTemplate(d, d.Body);
    }

    public void Factorial()
    {
        BeginInput(true);
        Editor.Insert(SymbolNode.Operator(SymbolKind.Factorial));
    }

    public void Square() => FixedPower("2");
    public void Cube() => FixedPower("3");
    public void Reciprocal() => FixedPower("-1");

    private void FixedPower(string exponent)
    {
        BeginInput(true);
        var power = new PowerNode();
        foreach (char c in exponent)
            power.Exponent.Add(c == '-' ? SymbolNode.Operator(SymbolKind.Minus) : SymbolNode.Digit(c));
        Editor.Insert(power);
    }

    /// <summary>xⁿ: an empty superscript box with the cursor inside.</summary>
    public void Power()
    {
        BeginInput(true);
        var power = new PowerNode();
        Editor.InsertTemplate(power, power.Exponent);
    }

    /// <summary>×10ⁿ: exponent box with the cursor inside.</summary>
    public void Exp10()
    {
        BeginInput(true);
        var node = new Exp10Node();
        Editor.InsertTemplate(node, node.Exponent);
    }

    public void Sqrt()
    {
        BeginInput(false);
        var root = new RootNode(withIndex: false);
        Editor.InsertTemplate(root, root.Radicand);
    }

    public void CubeRoot()
    {
        BeginInput(false);
        var root = new RootNode(withIndex: true);
        root.Index!.Add(SymbolNode.Digit('3'));
        Editor.InsertTemplate(root, root.Radicand);
    }

    /// <summary>ⁿ√: cursor starts in the index box; ▶ moves into the radicand.</summary>
    public void NthRoot()
    {
        BeginInput(false);
        var root = new RootNode(withIndex: true);
        Editor.InsertTemplate(root, root.Index);
    }

    public void LogBase()
    {
        BeginInput(false);
        var log = new LogBaseNode();
        Editor.InsertTemplate(log, log.Base);
    }

    /// <summary>∫: cursor starts in the integrand; ▶ then moves to the lower and upper bounds.</summary>
    public void Integral()
    {
        BeginInput(false);
        var integral = new IntegralNode();
        Editor.InsertTemplate(integral, integral.Integrand);
    }

    /// <summary>|x| template with the cursor between the bars.</summary>
    public void Abs()
    {
        BeginInput(false);
        var abs = new AbsNode();
        Editor.InsertTemplate(abs, abs.Content);
    }

    public void Log() => Function(FunctionKind.Log10);
    public void Ln() => Function(FunctionKind.Ln);

    /// <summary>
    /// 10ˣ: "10" followed by an empty superscript with the cursor inside. After a digit it needs an
    /// explicit ×, because unlike ℯˣ it starts with one itself: 5 10ˣ 3 was read as 510³.
    /// </summary>
    public void TenPower()
    {
        BeginInput(false);
        var (row, index) = Editor.Cursor;
        if (index > 0 && row[index - 1] is SymbolNode { Kind: SymbolKind.Digit or SymbolKind.DecimalPoint })
            Editor.Insert(SymbolNode.Operator(SymbolKind.Times));
        Editor.Insert(SymbolNode.Digit('1'));
        Editor.Insert(SymbolNode.Digit('0'));
        var power = new PowerNode();
        Editor.InsertTemplate(power, power.Exponent);
    }

    /// <summary>eˣ: "e" followed by an empty superscript with the cursor inside.</summary>
    public void EPower()
    {
        BeginInput(false);
        Editor.Insert(SymbolNode.Euler());
        var power = new PowerNode();
        Editor.InsertTemplate(power, power.Exponent);
    }

    // ----- editing -----

    public void Delete()
    {
        Error = null;
        if (_fresh) ResumeEditing();
        // At the very start, or stepping from one box to the next, DEL removes nothing. Then the
        // result still belongs to the expression, exactly as after ◀ (see ResumeEditing).
        if (Editor.Backspace()) DropResult();
    }

    /// <summary>
    /// AC: start over, but keep the calculation being dismissed as if "=" had been pressed. The live
    /// preview already shows its value, so AC followed by Ans has to mean the number that was on
    /// screen. An expression that does not evaluate is dropped and leaves Ans and the history alone,
    /// and so does one that was only looked at while stepping through the history, or one that takes
    /// so long that the preview gave up on it — no value was on screen, and AC is no key to wait for.
    /// </summary>
    public void Clear()
    {
        // A result still on screen is committed already; evaluating "Ans×2" again would double it.
        bool onlyRecalled = CanHistoryForward && SameText(_history[_historyCursor], Editor.Root);
        // An error on screen means the expression has just been evaluated, to no avail.
        if (!HasCommittedResult && !onlyRecalled && Error is null && !PreviewGaveUp) Evaluate();
        Editor.Clear();
        DropResult();
        Error = null;
        _fresh = false;
        // The replay cursor is part of the state AC resets. Leaving it mid-history made SHIFT+◀ a
        // dead key with entries still stored, and let SHIFT+▶ discard whatever was typed after AC.
        _historyCursor = _history.Count;
        _draft = null;
    }

    /// <summary>◀ — after a result this re-opens the expression with the cursor at its end.</summary>
    public void Left()
    {
        if (_fresh) { ResumeEditing(); RecalculateForAngleUnit(); Editor.MoveToEnd(); return; }
        Editor.MoveLeft();
    }

    /// <summary>▶ — after a result this re-opens the expression with the cursor at its start.</summary>
    public void Right()
    {
        if (_fresh) { ResumeEditing(); RecalculateForAngleUnit(); Editor.MoveToStart(); return; }
        Editor.MoveRight();
    }

    public void SetCursor(Cursor cursor)
    {
        if (_fresh) { ResumeEditing(); RecalculateForAngleUnit(); }
        Editor.SetCursor(cursor);
    }

    /// <summary>
    /// Re-open the committed expression for editing. The result stays on screen: ◀, ▶ and a tap
    /// change nothing, and re-previewing would evaluate "Ans×2" against the Ans it had just
    /// produced — so the displayed number doubled without a single edit.
    /// </summary>
    private void ResumeEditing()
    {
        _fresh = false;
        Error = null;
    }

    /// <summary>
    /// The display must not show sin(30 with the DEG label over the number RAD gave. The result is
    /// calculated again from the Ans it started from, so "Ans×2" does not double, and stays a
    /// committed one: Ans keeps being the number on screen.
    /// </summary>
    private void RecalculateForAngleUnit()
    {
        if (_lostToAngleUnit is { } lost && lost.UsedRadians == UseRadians)
        {
            Show(lost);
            return;
        }
        if (!HasCommittedResult || _resultUsedRadians == UseRadians) return;
        var outcome = new Outcome(Result, _symbolicResult, _constantForm, Answer, _resultUsedRadians, _resultUsedAnswer);
        Answer = _resultUsedAnswer;
        if (TryCalculate()) return;
        // Undefined in this unit. Ans stays the last number there was, and switching back finds it.
        Answer = outcome.Answer;
        _lostToAngleUnit = outcome;
    }

    private void Show(Outcome outcome)
    {
        (Result, _symbolicResult, _constantForm, Answer, _resultUsedRadians, _resultUsedAnswer) = outcome;
        _lostToAngleUnit = null;
        Error = null;
    }

    // ----- history replay -----

    public bool CanHistoryBack => _historyCursor > 0;
    public bool CanHistoryForward => _historyCursor < _history.Count;

    /// <summary>
    /// SHIFT+◀: recall the previous evaluated expression for editing (live preview shows its
    /// value). While the newest entry is still on screen with its result, the first step goes to the
    /// calculation before it; ◀ alone re-opens the one on screen.
    /// </summary>
    public void HistoryBack()
    {
        int target = _historyCursor;
        if (target == _history.Count)
        {
            _draft = HasCommittedResult ? new MathRow() : Editor.Root.Clone();
            if (HasCommittedResult && target > 0 && SameText(_history[target - 1], Editor.Root)) target--;
        }
        if (target == 0) return;
        _historyCursor = target - 1;
        Recall(_history[_historyCursor].Clone());
    }

    /// <summary>SHIFT+▶: step forward again, ending at whatever was being typed before stepping back.</summary>
    public void HistoryForward()
    {
        if (!CanHistoryForward) return;
        _historyCursor++;
        Recall(_historyCursor == _history.Count ? _draft ?? new MathRow() : _history[_historyCursor].Clone());
    }

    private void Recall(MathRow row)
    {
        Editor.Load(row);
        DropResult();
        Error = null;
        _fresh = false;
    }

    private static bool SameText(MathRow a, MathRow b) => Evaluation.MathText.ToText(a) == Evaluation.MathText.ToText(b);

    private void Remember(MathRow root)
    {
        if (_history.Count == 0 || !SameText(_history[^1], root))
        {
            _history.Add(root.Clone());
            if (_history.Count > MaxHistory) _history.RemoveAt(0);
        }
        _historyCursor = _history.Count;
        _draft = null;
    }

    // ----- evaluation -----

    /// <summary>"=": evaluate, store Ans, and show the result in the current display mode.</summary>
    public void Evaluate()
    {
        Error = null;
        if (Editor.IsEmpty || !TryCalculate()) return;
        _fresh = true;
        Editor.MoveToEnd();
        Remember(Editor.Root);
    }

    /// <summary>Sets the result and Ans from the expression in the editor, or the error it ends in.</summary>
    private bool TryCalculate()
    {
        var answer = Answer;
        try
        {
            var expr = RowParser.Parse(Editor.Root);
            // An X that nothing binds makes the answer an expression too. That is what continuing
            // from a symbolic result produces: (2X)+1 has no d/dX left in it, only the X.
            if (SymbolicMath.IsIndefinite(expr) || ExprMath.ContainsVariable(expr)) EvaluateSymbolically(expr);
            else
            {
                var value = new Evaluator(UseRadians, Answer).Evaluate(expr);
                DropResult();
                Result = value;
                Answer = value;
            }
            _resultUsedAnswer = answer;
            _resultUsedRadians = UseRadians;
            return true;
        }
        catch (CalculatorException ex)
        {
            Fail(ex.DisplayText);
        }
        catch (Exception)
        {
            // A calculator may not crash on a keystroke. Anything unexpected reads as a math error.
            Fail("Math ERROR");
        }
        return false;
    }

    /// <summary>d/dX with an empty point box: differentiate algebraically instead of sampling.</summary>
    private void EvaluateSymbolically(Expr expr)
    {
        var resolved = SymbolicMath.Resolve(expr, UseRadians, Answer);
        if (ExprMath.ContainsVariable(resolved))
        {
            // Ans keeps its previous value: an expression in X is not a number.
            DropResult();
            _symbolicResult = ExprRenderer.ToRow(resolved);
            return;
        }
        // The answer turned out to be constant (d/dX of 5X, or of πX, or anything at a point), so
        // it is an ordinary one: it goes into Ans and S⇔D applies to it like any other. If it has
        // no value, ln(0) say, this is where that is noticed.
        var value = new Evaluator(UseRadians, Answer).Evaluate(resolved);
        DropResult();
        bool showsItself = value.Exact is { } exact && ValueFormatter.CanShowExact(exact);
        if (!showsItself && SymbolicMath.IsClosedForm(resolved)) _constantForm = ExprRenderer.ToRow(resolved);
        Result = value;
        Answer = value;
    }

    private void Fail(string error)
    {
        Result = null;
        _symbolicResult = null;
        _constantForm = null;
        Error = error;
        _fresh = false;
    }

    /// <summary>S⇔D: switch the display mode between symbolic and decimal (see <see cref="ShowDecimal"/>).</summary>
    public void ToggleDisplayMode() => ShowDecimal = !ShowDecimal;

    /// <summary>
    /// How long the live preview may calculate before it shows nothing instead. It runs on the UI
    /// thread at every key press, and on a slow phone even the work budget of the evaluator adds up
    /// to seconds. "=" is not limited: whoever presses it wants the answer.
    /// </summary>
    public TimeSpan PreviewTimeLimit { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Everything the value of the preview depends on.</summary>
    private sealed record PreviewKey(string Expression, bool UseRadians, Exact? ExactAnswer, double Answer);

    private PreviewKey CurrentPreviewKey => new(RowCodec.Encode(Editor.Root), UseRadians, Answer.Exact, Answer.ToDouble());

    private PreviewKey? _previewKey;
    private Value? _preview;
    private bool _previewTimedOut;

    private bool PreviewGaveUp => _previewTimedOut && CurrentPreviewKey == _previewKey;

    /// <summary>
    /// Live value of the expression being typed, or null while it is incomplete/invalid. SHIFT, the
    /// arrows and S⇔D redraw the display as well but change nothing here, so the last value is kept.
    /// </summary>
    public Value? Preview()
    {
        if (Editor.IsEmpty) return null;
        var key = CurrentPreviewKey;
        if (key != _previewKey)
        {
            var evaluator = new Evaluator(UseRadians, Answer, PreviewTimeLimit);
            _preview = Preview(evaluator);
            _previewTimedOut = evaluator.TimedOut;
            _previewKey = key;
        }
        return _preview;
    }

    private Value? Preview(Evaluator evaluator)
    {
        try
        {
            return evaluator.Evaluate(Editor.Root);
        }
        catch (CalculatorException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;   // preview runs on every keypress; it is best-effort, never fatal
        }
    }

    /// <summary>What the result area should show right now; null for nothing.</summary>
    public MathRow? ResultRow()
    {
        if (Error is not null) return ValueFormatter.TextRow(Error);
        if (_symbolicResult is { } symbolic) return symbolic;
        if (Result is { } result)
            return !ShowDecimal && _constantForm is { } form ? form : ValueFormatter.ToRow(result, ShowDecimal);
        if (Editor.IsEmpty) return ValueFormatter.DecimalRow(0);
        var preview = Preview();
        return preview is { } p ? ValueFormatter.ToRow(p, ShowDecimal) : null;
    }

    /// <summary>
    /// The result on screen as one line of plain text, for the clipboard; null when there is
    /// nothing worth copying. What is copied is what is displayed, in the display mode currently
    /// selected — so S mode yields "(2√3+3)/3" and D mode "2.154700538" for the same value. An
    /// error message is not a result and copies as nothing.
    /// </summary>
    public string? ResultText()
    {
        if (Error is not null) return null;
        if (ResultRow() is not { } row) return null;
        string text = RowText.ToText(row);
        return text.Length == 0 ? null : text;
    }
}
