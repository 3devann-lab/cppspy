using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class Block
{
	public ulong Addr { get; }

	public int Index { get; set; }

	public List<Stmt> Stmts { get; } = new List<Stmt>();

	public List<Block> Preds { get; } = new List<Block>();

	public List<Block> Succs { get; } = new List<Block>();

	public List<PhiNode> Phis { get; } = new List<PhiNode>();

	public Terminator? Term
	{
		get
		{
			if (Stmts.Count <= 0)
			{
				return null;
			}
			List<Stmt> stmts = Stmts;
			return stmts[stmts.Count - 1] as Terminator;
		}
	}

	public Block? IDom { get; set; }

	public int Rpo { get; set; } = -1;

	public Block(ulong addr)
	{
		Addr = addr;
	}

	public override string ToString()
	{
		return $"B{Index}@{Addr:X}";
	}
}
