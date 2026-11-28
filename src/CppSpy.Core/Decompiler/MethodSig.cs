using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class MethodSig
{
	public required int MethodIndex { get; init; }

	public required string Name { get; init; }

	public required int DeclaringType { get; init; }

	public required bool IsStatic { get; init; }

	public required TypeRef Return { get; init; }

	public required ParamSig[] Params { get; init; }

	public bool IsCtor => Name == ".ctor";

	public bool HasThis => !IsStatic;
}
