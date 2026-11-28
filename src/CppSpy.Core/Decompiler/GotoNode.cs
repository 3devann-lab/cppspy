namespace CppSpy.Core.Decompiler;

public sealed class GotoNode(Block target) : Node()
{
	public Block Target { get; } = target;
}
