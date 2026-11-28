namespace CppSpy.Core.Decompiler;

public sealed record Un(UnOp Op, Expr A, int Width = 64) : Expr()
{
	public override int Bits => Width;
}
