namespace CppSpy.Core.Decompiler;

public sealed record UnboxValue(Expr Obj, int Bytes, bool Signed, bool IsFloat) : Expr()
{
	public override int Bits => Bytes * 8;
}
