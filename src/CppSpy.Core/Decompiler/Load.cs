namespace CppSpy.Core.Decompiler;

public sealed record Load(Expr Addr, int Bytes, bool Signed = false, bool IsFloat = false) : Expr()
{
	public override int Bits => Bytes * 8;
}
