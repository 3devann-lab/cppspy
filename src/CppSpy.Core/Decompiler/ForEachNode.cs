using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class ForEachNode(Var item, Expr collection, List<Node> body) : Node()
{
	public Var Item { get; } = item;

	public Expr Collection { get; set; } = collection;

	public List<Node> Body { get; set; } = body;
}
