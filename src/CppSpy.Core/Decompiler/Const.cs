namespace CppSpy.Core.Decompiler;

public sealed record Const(long Value, int Width = 64) : Expr()
{
	public override int Bits => Width;
}
