namespace CppSpy.Core.Decompiler;

public sealed record BoxedData(Expr Obj) : Expr()
{
	public override int Bits => 64;
}
