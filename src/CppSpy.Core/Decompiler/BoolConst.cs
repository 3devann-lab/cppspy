namespace CppSpy.Core.Decompiler;

public sealed record BoolConst(bool Value) : Expr()
{
	public override int Bits => 1;
}
