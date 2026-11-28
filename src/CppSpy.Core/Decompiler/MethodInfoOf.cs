namespace CppSpy.Core.Decompiler;

public sealed record MethodInfoOf(int MethodIndex) : Expr()
{
	public override int Bits => 64;
}
