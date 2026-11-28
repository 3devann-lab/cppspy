namespace CppSpy.Core.Decompiler;

public sealed record AddrOf(Expr Inner) : Expr()
{
	public override int Bits => 64;
}
