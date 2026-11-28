using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class DoWhileNode(List<Node> body, Expr cond) : Node()
{
	public List<Node> Body { get; set; } = body;

	public Expr Cond { get; set; } = cond;
}
