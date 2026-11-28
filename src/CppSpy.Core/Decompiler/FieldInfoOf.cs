namespace CppSpy.Core.Decompiler;

public sealed record FieldInfoOf(int FieldIndex) : Expr()
{
	public override int Bits => 64;
}
