namespace CppSpy.Core.Decompiler;

public sealed record NullConst : Expr
{
	public override int Bits => 64;
}
