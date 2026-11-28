namespace CppSpy.Core.Decompiler;

public sealed record Bin(BinOp Op, Expr A, Expr B, int Width = 64) : Expr()
{
	public override int Bits => Width;
}
