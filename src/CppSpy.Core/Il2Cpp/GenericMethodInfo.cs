namespace CppSpy.Core.Il2Cpp;

public sealed class GenericMethodInfo
{
	public required int SpecIndex { get; init; }

	public required int MethodDefIndex { get; init; }

	public required TypeRef[] ClassArgs { get; init; }

	public required TypeRef[] MethodArgs { get; init; }

	public ulong Address { get; set; }
}
