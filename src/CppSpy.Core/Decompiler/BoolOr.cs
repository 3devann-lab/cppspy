namespace CppSpy.Core.Decompiler;

public sealed record BoolOr(Expr A, Expr B) : Expr()
{
	public override int Bits => 1;
}
