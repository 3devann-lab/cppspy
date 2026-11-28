using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class IfNode(Expr cond, List<Node> then, List<Node>? @else) : Node()
{
	public Expr Cond { get; set; } = cond;

	public List<Node> Then { get; set; } = then;

	public List<Node>? Else { get; set; } = @else;
}
