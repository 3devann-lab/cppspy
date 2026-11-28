namespace CppSpy.Core.Decompiler;

public sealed record FlagsConst(int Nzcv) : Expr()
{
	public override int Bits => 0;
}
