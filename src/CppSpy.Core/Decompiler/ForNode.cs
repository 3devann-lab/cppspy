using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class ForNode(List<Node> init, Expr cond, List<Node> step, List<Node> body) : Node()
{
	public List<Node> Init { get; } = init;

	public Expr Cond { get; } = cond;

	public List<Node> Step { get; } = step;

	public List<Node> Body { get; } = body;
}
