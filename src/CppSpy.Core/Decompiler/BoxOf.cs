namespace CppSpy.Core.Decompiler;

public sealed record BoxOf(int TypeIndex, Expr Value) : Expr()
{
	public override int Bits => 64;
}
