namespace CppSpy.Core.Decompiler;

public sealed record StringLength(Expr Str) : Expr()
{
	public override int Bits => 32;
}
