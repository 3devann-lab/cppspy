namespace CppSpy.Core.Decompiler;

public sealed record Ext(bool Signed, int FromBits, Expr A) : Expr()
{
	public override int Bits => 64;
}
