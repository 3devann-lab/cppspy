using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class Assign : Stmt
{
	public Var Dst { get; set; }

	public Expr Value { get; set; }

	public Assign(Var dst, Expr value)
	{
		Dst = dst;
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

	public override IEnumerable<Var> Defs()
	{
		yield return Dst;
	}
}
