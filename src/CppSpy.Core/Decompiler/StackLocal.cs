using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class StackLocal
{
	public required long Offset { get; init; }

	public required int Size { get; init; }

	public required TypeRef Type { get; init; }

	public required CsType Cs { get; init; }

	public required Var Var { get; init; }

	public bool IsStruct => Cs.Kind == CsKind.Struct;

	public bool IsFloat => Cs.IsFloating;
}
