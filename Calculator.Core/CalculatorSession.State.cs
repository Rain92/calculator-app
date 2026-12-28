using System.Globalization;
using System.Numerics;
using System.Text;
using Calculator.Core.Editing;
using Calculator.Core.Numerics;

namespace Calculator.Core;

/// <summary>
/// Saving and restoring a session. Android may take the process away whenever the app is not in
/// front, and recreates the activity for several configuration changes; the calculation on screen,
/// Ans and the history have to be there again afterwards. The angle unit and the display mode are
/// not included: the app stores those as settings of their own.
/// </summary>
public sealed partial class CalculatorSession
{
    private const string StateVersion = "calculator-session-1";

    /// <summary>The session as text, one "name=value" per line.</summary>
    public string SaveState()
    {
        var sb = new StringBuilder(StateVersion);
        void Line(string name, string value) => sb.Append('\n').Append(name).Append('=').Append(value);

        Line("editor", RowCodec.Encode(Editor.Root));
        Line("cursor", Number(Editor.AllCursorPositions().TakeWhile(c => c != Editor.Cursor).Count()));
        Line("ans", Encode(Answer));
        foreach (var row in _history) Line("history", RowCodec.Encode(row));
        Line("historyCursor", Number(_historyCursor));
        if (_draft is not null) Line("draft", RowCodec.Encode(_draft));
        if (HasCommittedResult)
        {
            Line("finished", _fresh ? "1" : "0");
            Line("usedRadians", _resultUsedRadians ? "1" : "0");
            Line("usedAns", Encode(_resultUsedAnswer));
            if (Result is { } result) Line("result", Encode(result));
            if (_symbolicResult is not null) Line("symbolic", RowCodec.Encode(_symbolicResult));
            if (_constantForm is not null) Line("constantForm", RowCodec.Encode(_constantForm));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Takes over what <see cref="SaveState"/> wrote. Anything it cannot read, such as the format of
    /// another version, leaves the session as it is and returns false.
    /// </summary>
    public bool RestoreState(string? state)
    {
        if (string.IsNullOrEmpty(state)) return false;
        try
        {
            string[] lines = state.Split('\n');
            if (lines[0] != StateVersion) return false;
            var history = new List<MathRow>();
            var values = new Dictionary<string, string>();
            foreach (string line in lines.Skip(1))
            {
                int separator = line.IndexOf('=');
                string name = line[..separator], value = line[(separator + 1)..];
                if (name == "history") history.Add(RowCodec.Decode(value));
                else values[name] = value;
            }

            MathRow? Row(string name) => values.TryGetValue(name, out var text) ? RowCodec.Decode(text) : null;
            Value? Stored(string name) => values.TryGetValue(name, out var text) ? DecodeValue(text) : null;

            var editor = Row("editor") ?? new MathRow();
            int cursor = Number(values["cursor"]);
            int historyCursor = Math.Clamp(Number(values["historyCursor"]), 0, history.Count);
            var outcome = new Outcome(Stored("result"), Row("symbolic"), Row("constantForm"), Stored("ans") ?? Value.Zero,
                values.GetValueOrDefault("usedRadians") == "1", Stored("usedAns") ?? Value.Zero);
            var draft = Row("draft");

            // Everything could be read; only now is anything overwritten.
            Editor.Load(editor);
            foreach (var position in Editor.AllCursorPositions().Skip(cursor).Take(1).ToList()) Editor.SetCursor(position);
            _history.Clear();
            _history.AddRange(history);
            _historyCursor = historyCursor;
            _draft = draft;
            Show(outcome);
            _fresh = HasCommittedResult && values.GetValueOrDefault("finished") == "1";
            return true;
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or KeyNotFoundException or CalculatorException)
        {
            return false;
        }
    }

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
    private static int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);

    // "~2.5" for a double, and one "numerator/denominator/radicand/power of π" per term for an exact
    // number: Ans = √2 has to come back as √2.
    private static string Encode(Value value)
    {
        if (value.Exact is not { } exact) return "~" + value.ToDouble().ToString("R", CultureInfo.InvariantCulture);
        return string.Join(' ', exact.Terms.Select(t => string.Create(CultureInfo.InvariantCulture,
            $"{t.Coefficient.Numerator}/{t.Coefficient.Denominator}/{t.Radicand}/{t.PiPower}")));
    }

    private static Value DecodeValue(string text)
    {
        if (text.StartsWith('~')) return Value.FromDouble(double.Parse(text[1..], CultureInfo.InvariantCulture));
        var terms = new List<ExactTerm>();
        foreach (string term in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = term.Split('/');
            if (parts.Length != 4) throw new FormatException("Not a number");
            BigInteger Part(int i) => BigInteger.Parse(parts[i], CultureInfo.InvariantCulture);
            terms.Add(new ExactTerm(new BigRational(Part(0), Part(1)), Part(2), (int)Part(3)));
        }
        return Value.FromExact(Exact.FromTerms(terms));
    }
}
