namespace CppSpy.Core.Decompiler;

public sealed class DefaultLiftContext : ILiftContext
{
	public static readonly DefaultLiftContext Instance = new DefaultLiftContext();

	public bool IsNoReturn(ulong addr)
	{
		return false;
	}

	public bool IsFunctionStart(ulong addr)
	{
		return false;
	}
}
