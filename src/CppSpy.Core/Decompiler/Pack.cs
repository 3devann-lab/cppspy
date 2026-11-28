using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed record Pack(List<Expr> Lanes) : Expr()
{
	public override int Bits => 32 * Lanes.Count;

	public bool Equals(Pack? o)
	{
		if ((object)o != null)
		{
			return Lanes.SequenceEqual(o.Lanes);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Lanes.Count, (Lanes.Count > 0) ? Lanes[0] : null);
	}
}
