namespace CppSpy.Core.Decompiler;

public sealed record FlagsFloat(Expr A, Expr B, bool IsDouble) : Expr()
{
	public override int Bits => 0;
}
