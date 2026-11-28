namespace CppSpy.Core.Decompiler;

public sealed record InterfaceInvokeData(Expr Obj, int InterfaceType, int Slot) : Expr()
{
	public override int Bits => 64;
}
