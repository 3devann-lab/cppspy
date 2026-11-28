namespace CppSpy.Core.Decompiler;

public enum RuntimeRole
{
	None,
	ObjectNew,
	Box,
	Unbox,
	ClassInit,
	Throw,
	ArrayNew,
	ArrayNewElement,
	StringNew,
	WriteBarrier,
	TypeGetObject,
	ResolveIcall,
	Other
}
