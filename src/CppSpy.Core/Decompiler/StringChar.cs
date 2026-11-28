namespace CppSpy.Core.Decompiler;

public sealed record StringChar(Expr Str, Expr Index) : Expr()
{
	public override int Bits => 16;
}
