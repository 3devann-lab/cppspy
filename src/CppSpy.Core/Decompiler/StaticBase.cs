namespace CppSpy.Core.Decompiler;

public sealed record StaticBase(int TypeIndex) : Expr()
{
	public override int Bits => 64;
}
