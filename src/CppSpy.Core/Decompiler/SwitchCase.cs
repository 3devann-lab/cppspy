using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class SwitchCase(List<long> values, List<Node> body)
{
	public List<long> Values { get; } = values;

	public List<Node> Body { get; } = body;
}
