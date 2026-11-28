using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class SwitchJump : Terminator
{
	public Expr Value { get; set; }

	public List<Block> Cases { get; set; }

	public Block Default { get; set; }

	public SwitchJump(Expr value, List<Block> cases, Block @default)
	{
		Value = value;
		Cases = cases;
		Default = @default;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		Value = f(Value);
	}

	public override IEnumerable<Expr> Operands()
	{
		yield return Value;
	}
}
