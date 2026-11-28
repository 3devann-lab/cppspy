namespace CppSpy.Core.Decompiler;

public sealed record NewObject(int TypeIndex) : Expr()
{
	public override int Bits => 64;
}
