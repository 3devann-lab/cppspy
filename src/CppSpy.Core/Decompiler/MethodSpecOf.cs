namespace CppSpy.Core.Decompiler;

public sealed record MethodSpecOf(int SpecIndex) : Expr()
{
	public override int Bits => 64;
}
