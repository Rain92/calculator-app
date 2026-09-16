using Calculator.Core.Editing;
using Calculator.Core.Numerics;

namespace Calculator.Core.Evaluation;

/// <summary>Evaluatable abstract syntax tree produced from an editor row by <see cref="RowParser"/>.</summary>
public abstract record Expr;

public sealed record NumberExpr(BigRational Value) : Expr;

public enum ConstantKind { Pi, E, Ans }
public sealed record ConstantExpr(ConstantKind Kind) : Expr;

public enum UnaryOp { Negate, Factorial }
public sealed record UnaryExpr(UnaryOp Op, Expr Operand) : Expr;

public enum BinaryOp { Add, Subtract, Multiply, Divide, Power, Permutation, Combination }
public sealed record BinaryExpr(BinaryOp Op, Expr Left, Expr Right) : Expr;

public sealed record FunctionExpr(FunctionKind Function, Expr Argument) : Expr;

/// <summary>√Radicand when Index is null, otherwise the Index-th root.</summary>
public sealed record RootExpr(Expr? Index, Expr Radicand) : Expr;

public sealed record LogBaseExpr(Expr Base, Expr Argument) : Expr;

/// <summary>The integration variable X; only defined while an integrand is being evaluated.</summary>
public sealed record VariableExpr : Expr;

/// <summary>
/// ∫ of Integrand dX: definite from Lower to Upper and evaluated numerically, or — when both
/// bound boxes were left empty — the indefinite integral, found symbolically.
/// </summary>
public sealed record IntegralExpr(Expr? Lower, Expr? Upper, Expr Integrand) : Expr;

/// <summary>Σ (or Π when IsProduct) of Body for integer X from Lower to Upper; exact when the terms are.</summary>
public sealed record SumExpr(bool IsProduct, Expr Lower, Expr Upper, Expr Body) : Expr;

/// <summary>
/// Derivative of Body with respect to X. Numeric at Point, or — when the point box was left
/// empty — symbolic, differentiated algebraically into an expression in X.
/// </summary>
public sealed record DerivativeExpr(Expr? Point, Expr Body) : Expr;
