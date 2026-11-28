using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class ThrowStmt : Terminator
{
	public Expr Exception { get; set; }

	public ThrowStmt(Expr exception)
	{
		Exception = exception;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		Exception = f(Exception);
	}

	public override IEnumerable<Expr> Operands()
	{
		yield return Exception;
	}
}
