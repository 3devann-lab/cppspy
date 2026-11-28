namespace CppSpy.Core.Decompiler;

public sealed record StaticFieldAccess(int FieldIndex, int Bytes) : Expr()
{
	public override int Bits => Bytes * 8;
}
