namespace CppSpy.Core.Decompiler;

public interface ILiftContext
{
	bool IsNoReturn(ulong addr);

	bool IsFunctionStart(ulong addr);
}
