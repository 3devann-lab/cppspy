namespace CppSpy.Core.Decompiler;

public sealed class ThrowNode(Expr value) : Node()
{
	public Expr Value { get; set; } = value;
}
