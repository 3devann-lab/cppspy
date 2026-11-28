using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed record NewValue(CsType Type, int MethodIndex, int GenericIndex, List<Expr> Args) : Expr()
{
	public override int Bits => 64;

	public bool Equals(NewValue? o)
	{
		if ((object)o != null && Type.Equals(o.Type) && MethodIndex == o.MethodIndex && GenericIndex == o.GenericIndex)
		{
			return Args.SequenceEqual(o.Args);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Type, MethodIndex, Args.Count);
	}
}
