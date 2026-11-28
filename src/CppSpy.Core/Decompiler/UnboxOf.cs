namespace CppSpy.Core.Decompiler;

public sealed record UnboxOf(Expr Obj, int TypeIndex) : Expr()
{
	public override int Bits => 64;
}
