using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class Unreachable : Terminator
{
	public string? Reason { get; set; }

	public override void MapExprs(Func<Expr, Expr> f)
	{
	}

	public override IEnumerable<Expr> Operands()
	{
		return Array.Empty<Expr>();
	}
}
