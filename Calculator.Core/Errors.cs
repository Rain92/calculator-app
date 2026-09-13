namespace Calculator.Core;

/// <summary>Base class for every error the calculator surfaces to the user.</summary>
public abstract class CalculatorException : Exception
{
    protected CalculatorException(string message) : base(message) { }

    /// <summary>Short label shown in the result area ("Math ERROR", "Syntax ERROR").</summary>
    public abstract string DisplayText { get; }
}

/// <summary>
/// The expression is not finished yet (empty template box, dangling operator, ...).
/// Live preview shows nothing for this; pressing "=" reports it as a syntax error.
/// </summary>
public sealed class IncompleteExpressionException : CalculatorException
{
    public IncompleteExpressionException(string message = "Incomplete expression") : base(message) { }
    public override string DisplayText => "Syntax ERROR";
}

/// <summary>The expression can never evaluate as written (e.g. ")(" or "2..3").</summary>
public sealed class SyntaxErrorException : CalculatorException
{
    public SyntaxErrorException(string message) : base(message) { }
    public override string DisplayText => "Syntax ERROR";
}

/// <summary>Well-formed but mathematically undefined (division by zero, √-1, 2.5!, ...).</summary>
public sealed class MathErrorException : CalculatorException
{
    public MathErrorException(string message) : base(message) { }
    public override string DisplayText => "Math ERROR";
}
