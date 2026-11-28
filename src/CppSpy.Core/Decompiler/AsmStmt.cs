using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class AsmStmt : Stmt
{
	public string Text { get; }

	public List<Expr> Reads { get; } = new List<Expr>();

	public List<Var> Writes { get; } = new List<Var>();

	public override bool HasSideEffects => true;

	public AsmStmt(string text)
	{
		Text = text;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		for (int i = 0; i < Reads.Count; i++)
		{
			Reads[i] = f(Reads[i]);
		}
	}

	public override IEnumerable<Expr> Operands()
	{
		return Reads;
	}

	public override IEnumerable<Var> Defs()
	{
		return Writes;
	}
}
