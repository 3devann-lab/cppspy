namespace CppSpy.Core.Decompiler;

public sealed record FieldAccess(Expr Object, int FieldIndex, int Bytes) : Expr()
{
	public override int Bits => Bytes * 8;
}
