namespace CppSpy.Core.Decompiler;

public sealed record BoolAnd(Expr A, Expr B) : Expr()
{
	public override int Bits => 1;
}
