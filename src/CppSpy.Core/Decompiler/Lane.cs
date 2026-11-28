namespace CppSpy.Core.Decompiler;

public sealed record Lane(Expr Vec, int Index) : Expr()
{
	public override int Bits => 32;
}
