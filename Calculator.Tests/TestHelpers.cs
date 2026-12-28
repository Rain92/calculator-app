global using Real = System.Numerics.Decimal128;

using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;

namespace Calculator.Tests;

internal static class TestHelpers
{
    public static Value EvalValue(string text, bool radians = true)
        => new Evaluator(radians).Evaluate(MathText.Parse(text));

    public static double Eval(string text, bool radians = true) => EvalValue(text, radians).ToDouble();

    /// <summary>Linear text of the editor tree, with ▢ for empty boxes.</summary>
    public static string Text(MathRow row) => MathText.ToText(row);
    public static string Text(MathEditor editor) => MathText.ToText(editor.Root);

    /// <summary>The symbolic string of an exact result, or "≈value" for an approximation.</summary>
    public static string Exact(string text, bool radians = true)
    {
        var v = EvalValue(text, radians);
        return v.IsExact ? v.Exact!.ToString() : "≈" + v.ToDouble();
    }
}
