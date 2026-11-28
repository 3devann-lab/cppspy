using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed record MakeStruct(CsType Type, List<Expr> Parts) : Expr()
{
	public override int Bits => 64;

	public bool Equals(MakeStruct? o)
	{
		if ((object)o != null && Type.Equals(o.Type))
		{
			return Parts.SequenceEqual(o.Parts);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Type, Parts.Count);
	}
}
