using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class CallStmt : Stmt
{
	public CallTarget Target { get; set; }

	public List<Expr> RegArgs { get; set; } = new List<Expr>();

	public List<Expr> Args { get; set; } = new List<Expr>();

	public List<Var> Outputs { get; set; } = new List<Var>();

	public bool NoReturn { get; set; }

	public bool IsTailCall { get; set; }

	public long StackBase { get; set; }

	public bool Resolved { get; set; }

	public override bool HasSideEffects => true;

	public CallStmt(CallTarget target)
	{
		Target = target;
	}

	public override void MapExprs(Func<Expr, Expr> f)
	{
		if (Target is IndirectTarget indirectTarget)
		{
			Target = indirectTarget with
			{
				Address = f(indirectTarget.Address)
			};
		}
		for (int i = 0; i < RegArgs.Count; i++)
		{
			RegArgs[i] = f(RegArgs[i]);
		}
		for (int j = 0; j < Args.Count; j++)
		{
			Args[j] = f(Args[j]);
		}
	}

	public override IEnumerable<Expr> Operands()
	{
		if (Target is IndirectTarget indirectTarget)
		{
			yield return indirectTarget.Address;
		}
		foreach (Expr regArg in RegArgs)
		{
			yield return regArg;
		}
		foreach (Expr arg in Args)
		{
			yield return arg;
		}
	}

	public override IEnumerable<Var> Defs()
	{
		return Outputs;
	}
}
