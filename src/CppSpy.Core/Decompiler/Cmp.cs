namespace CppSpy.Core.Decompiler;

public sealed record Cmp(Cc Cc, Expr A, Expr B, int Width = 64, bool IsFloat = false) : Expr()
{
	public override int Bits => 1;
}
