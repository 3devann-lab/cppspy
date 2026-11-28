namespace CppSpy.Core.Decompiler;

public sealed record Cvt(CvtKind Kind, Expr A, int ToBits, int FromBits) : Expr()
{
	public override int Bits => ToBits;
}
