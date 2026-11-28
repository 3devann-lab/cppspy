using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class StoreStmt : Stmt
{
	public bool IsLValue { get; set; }

	public bool CallArgHint { get; set; }

	public Expr Address { get; set; }

	public Expr Value { get; set; }

	public int Bytes { get; }

	public bool IsFloat { get; }

	public override bool HasSideEffects => true;

	public StoreStmt(Expr addr, Expr value, int bytes, bool isFloat = false)
	{
		Address = addr;
		Value = value;
		Bytes = bytes;
		IsFloat = isFloat;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		Address = f(Address);
		Value = f(Value);
	}

	public override IEnumerable<Expr> Operands()
	{
		yield return Address;
		yield return Value;
	}
}
