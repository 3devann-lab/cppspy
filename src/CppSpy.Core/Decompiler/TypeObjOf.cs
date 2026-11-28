namespace CppSpy.Core.Decompiler;

public sealed record TypeObjOf(int TypeIndex) : Expr()
{
	public override int Bits => 64;
}
