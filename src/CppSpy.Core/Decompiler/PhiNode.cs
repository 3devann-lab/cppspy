using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class PhiNode
{
	public Var Dst { get; set; }

	public Var Arch { get; }

	public Dictionary<Block, Expr> Inputs { get; } = new Dictionary<Block, Expr>();

	public PhiNode(Var dst, Var arch)
	{
		Dst = dst;
		Arch = arch;
		dst.PhiDef = this;
	}
}
