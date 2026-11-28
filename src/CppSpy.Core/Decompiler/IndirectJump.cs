using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class IndirectJump : Terminator
{
	public Expr Target { get; set; }

	public IndirectJump(Expr target)
	{
		Target = target;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		Target = f(Target);
	}

	public override IEnumerable<Expr> Operands()
	{
		yield return Target;
	}
}
