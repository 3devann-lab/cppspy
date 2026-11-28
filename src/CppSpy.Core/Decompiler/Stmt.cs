using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public abstract class Stmt
{
	public ulong Addr { get; set; }

	public Block? Block { get; set; }

	public virtual bool HasSideEffects => false;

	public abstract void MapExprs(Func<Expr, Expr> f);

	public abstract IEnumerable<Expr> Operands();

	public virtual IEnumerable<Var> Defs()
	{
		return Array.Empty<Var>();
	}
}
