namespace CppSpy.Core.Decompiler;

public sealed record FBin(FOp Op, Expr A, Expr B, bool IsDouble) : Expr()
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
