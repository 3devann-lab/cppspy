namespace CppSpy.Core.Decompiler;

public sealed record NewArray(int ElementTypeIndex, Expr Length) : Expr()
{
	public override int Bits => 64;
}
