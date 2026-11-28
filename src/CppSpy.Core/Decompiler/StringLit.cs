namespace CppSpy.Core.Decompiler;

public sealed record StringLit(string Value) : Expr()
{
	public override int Bits => 64;
}
