namespace CppSpy.Core.Decompiler;

public sealed record BoolNot(Expr A) : Expr()
{
	public override int Bits => 1;
}
