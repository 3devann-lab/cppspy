namespace CppSpy.Core.Decompiler;

public sealed record DefaultOf(CsType Type) : Expr()
{
	public override int Bits => 64;
}
