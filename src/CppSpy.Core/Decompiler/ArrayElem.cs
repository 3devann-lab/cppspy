namespace CppSpy.Core.Decompiler;

public sealed record ArrayElem(Expr Array, Expr Index, int ElemBytes, bool IsFloat = false) : Expr()
{
	public override int Bits => ElemBytes * 8;
}
