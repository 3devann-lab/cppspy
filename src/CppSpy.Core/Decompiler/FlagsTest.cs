namespace CppSpy.Core.Decompiler;

public sealed record FlagsTest(Expr A, Expr B, int Width) : Expr()
{
	public override int Bits => 0;
}
