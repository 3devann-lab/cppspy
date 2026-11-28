namespace CppSpy.Core.Decompiler;

public sealed class ReturnNode(Expr? value) : Node()
{
	public Expr? Value { get; set; } = value;
}
