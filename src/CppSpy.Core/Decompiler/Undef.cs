namespace CppSpy.Core.Decompiler;

public sealed record Undef : Expr
{
	public override int Bits => 64;
}
