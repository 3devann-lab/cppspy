namespace CppSpy.Core.Decompiler;

public sealed record FlagsSelect(Expr Cond, Expr IfTrue, Expr IfFalse) : Expr()
{
	public override int Bits => 0;
}
