using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class SwitchNode(Expr value, List<SwitchCase> cases, List<Node>? @default) : Node()
{
	public Expr Value { get; set; } = value;

	public List<SwitchCase> Cases { get; } = cases;

	public List<Node>? Default { get; } = @default;
}
