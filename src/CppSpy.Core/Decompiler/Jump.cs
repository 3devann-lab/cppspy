using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class Jump : Terminator
{
	public Block Target { get; set; }

	public Jump(Block target)
	{
		Target = target;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
	}

	public override IEnumerable<Expr> Operands()
	{
		return Array.Empty<Expr>();
	}
}
