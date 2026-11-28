namespace CppSpy.Core.Decompiler;

public sealed record Trunc(Expr A, int Width) : Expr()
{
	public override int Bits => Width;
}
