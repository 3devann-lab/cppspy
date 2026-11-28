namespace CppSpy.Core.Decompiler;

public sealed record ArrayLength(Expr Array) : Expr()
{
	public override int Bits => 32;
}
