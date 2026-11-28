namespace CppSpy.Core.Decompiler;

public sealed record StackAddr(long Offset) : Expr()
{
	public override int Bits => 64;
}
