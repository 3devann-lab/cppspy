using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class ExprStmt : Stmt
{
	public Expr Value { get; set; }

	public override bool HasSideEffects => true;

	public ExprStmt(Expr value)
	{
		Value = value;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		Value = f(Value);
	}

	public override IEnumerable<Expr> Operands()
	{
		yield return Value;
	}
}
