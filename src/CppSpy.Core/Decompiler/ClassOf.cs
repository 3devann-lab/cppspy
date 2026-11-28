namespace CppSpy.Core.Decompiler;

public sealed record ClassOf(int TypeIndex, int SlotKind = 1) : Expr()
{
	public override int Bits => 64;
}
