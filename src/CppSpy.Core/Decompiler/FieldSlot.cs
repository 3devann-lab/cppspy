using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class FieldSlot
{
	public required int FieldIndex { get; init; }

	public required int Owner { get; init; }

	public required string Name { get; init; }

	public required TypeRef Type { get; init; }

	public int Offset { get; init; }

	public int Size { get; set; }

	public bool IsStatic { get; init; }

	public bool IsFloat { get; init; }
}
