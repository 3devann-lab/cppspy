using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed record CallExpr(CallTarget Target, List<Expr> Args, int Width = 64) : Expr()
{
	public override int Bits => Width;

	public bool Equals(CallExpr? o)
	{
		if ((object)o != null && Width == o.Width && Target.Equals(o.Target))
		{
			return Args.SequenceEqual(o.Args);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Target, Args.Count, Width);
	}
}
