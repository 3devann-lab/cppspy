namespace CppSpy.Core.Decompiler;

public sealed record FlagsSub(Expr A, Expr B, int Width) : Expr()
{
	public override int Bits => 0;
}
