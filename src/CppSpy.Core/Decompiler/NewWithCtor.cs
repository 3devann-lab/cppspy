using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed record NewWithCtor(int TypeIndex, int MethodIndex, List<Expr> Args) : Expr()
{
	public override int Bits => 64;

	public bool Equals(NewWithCtor? o)
	{
		if ((object)o != null && TypeIndex == o.TypeIndex && MethodIndex == o.MethodIndex)
		{
			return Args.SequenceEqual(o.Args);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(TypeIndex, MethodIndex, Args.Count);
	}
}
