namespace CppSpy.Core.Decompiler;

public sealed record VirtualInvokeData(Expr Obj, int VtableOffset) : Expr()
{
	public override int Bits => 64;
}
