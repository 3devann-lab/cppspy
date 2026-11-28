namespace CppSpy.Core.Decompiler;

public sealed record FConst(double Value, bool IsDouble) : Expr()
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
