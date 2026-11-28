namespace CppSpy.Core.Decompiler;

public sealed record StructPart(Expr Struct, int Index, bool IsDouble) : Expr()
{
	public override int Bits
	{
		get
		{
			if (!IsDouble)
			{
				return 32;
			}
			return 64;
		}
	}
}
