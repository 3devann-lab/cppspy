namespace CppSpy.Core.Decompiler;

public sealed class LabelNode(Block target) : Node()
{
	public Block Target { get; } = target;
}
