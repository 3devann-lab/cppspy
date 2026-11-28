using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed record Intrinsic(string Name, List<Expr> Args, int Width = 64) : Expr()
{
	public override int Bits => Width;

	public bool Equals(Intrinsic? o)
	{
		if ((object)o != null && Name == o.Name && Width == o.Width)
		{
			return Args.SequenceEqual(o.Args);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Name, Args.Count, Width);
	}
}
