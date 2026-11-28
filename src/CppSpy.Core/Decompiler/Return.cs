using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class Return : Terminator
{
	public List<Expr> RegValues { get; set; } = new List<Expr>();

	public Expr? Value { get; set; }

	public override void MapExprs(Func<Expr, Expr> f)
	{
		for (int i = 0; i < RegValues.Count; i++)
		{
			RegValues[i] = f(RegValues[i]);
		}
		if ((object)Value != null)
		{
			Value = f(Value);
		}
	}

	public override IEnumerable<Expr> Operands()
	{
		foreach (Expr regValue in RegValues)
		{
			yield return regValue;
		}
		if ((object)Value != null)
		{
			yield return Value;
		}
	}
}
