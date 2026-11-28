namespace CppSpy.Core.Decompiler;

public sealed record CcOf(Cc Cc, Expr Flags) : Expr()
{
	public override int Bits => 1;
}
