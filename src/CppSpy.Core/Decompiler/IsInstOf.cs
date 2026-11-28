namespace CppSpy.Core.Decompiler;

public sealed record IsInstOf(Expr Obj, int TypeIndex, bool Throwing) : Expr()
{
	public override int Bits => 64;
}
