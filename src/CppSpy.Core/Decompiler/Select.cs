namespace CppSpy.Core.Decompiler;

public sealed record Select(Expr Cond, Expr IfTrue, Expr IfFalse) : Expr()
{
	public override int Bits => IfTrue.Bits;
}
