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

public enum BinaryOp { Add, Subtract, Multiply, Divide, Modulo, Power, Permutation, Combination }
public sealed record BinaryExpr(BinaryOp Op, Expr Left, Expr Right) : Expr;

public sealed record FunctionExpr(FunctionKind Function, Expr Argument) : Expr;

/// <summary>√Radicand when Index is null, otherwise the Index-th root.</summary>
public sealed record RootExpr(Expr? Index, Expr Radicand) : Expr;

public sealed record LogBaseExpr(Expr Base, Expr Argument) : Expr;

/// <summary>The integration variable X; only defined while an integrand is being evaluated.</summary>
public sealed record VariableExpr : Expr;

/// <summary>∫ from Lower to Upper of Integrand dX, evaluated numerically.</summary>
public sealed record IntegralExpr(Expr Lower, Expr Upper, Expr Integrand) : Expr;
