using System;

namespace CppSpy.Core.Decompiler;

public sealed record VarRef(Var Var) : Expr()
{
	public override int Bits
	{
		get
		{
			if (Var.Class != RegClass.Float)
			{
				return Var.Bits;
			}
			return Math.Max(32, Var.Bits);
		}
	}
}
