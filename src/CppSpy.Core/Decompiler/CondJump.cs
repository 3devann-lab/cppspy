using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class CondJump : Terminator
{
	public Expr Cond { get; set; }

	public Block IfTrue { get; set; }

	public Block IfFalse { get; set; }

	public CondJump(Expr cond, Block ifTrue, Block ifFalse)
	{
		Cond = cond;
		IfTrue = ifTrue;
		IfFalse = ifFalse;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		Cond = f(Cond);
	}

	public override IEnumerable<Expr> Operands()
	{
		yield return Cond;
	}
}
