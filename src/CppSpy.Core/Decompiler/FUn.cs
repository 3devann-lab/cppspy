namespace CppSpy.Core.Decompiler;

public sealed record FUn(FOp Op, Expr A, bool IsDouble) : Expr()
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
