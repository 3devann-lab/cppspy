using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class WhileNode(Expr? cond, List<Node> body) : Node()
{
	public Expr? Cond { get; set; } = cond;

	public List<Node> Body { get; set; } = body;
}
