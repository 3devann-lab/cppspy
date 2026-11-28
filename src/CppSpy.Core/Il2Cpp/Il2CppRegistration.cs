using System.Collections.Generic;

namespace CppSpy.Core.Il2Cpp;

public sealed class Il2CppRegistration
{
	public ulong MetadataRegistration { get; init; }

	public ulong CodeRegistration { get; init; }

	public long TypesCount { get; init; }

	public ulong Types { get; init; }

	public long GenericInstsCount { get; init; }

	public ulong GenericInsts { get; init; }

	public long MethodSpecsCount { get; init; }

	public ulong MethodSpecs { get; init; }

	public long GenericMethodTableCount { get; init; }

	public ulong GenericMethodTable { get; init; }

	public ulong FieldOffsets { get; init; }

	public long FieldOffsetsCount { get; init; }

	public long GenericMethodPointersCount { get; init; }

	public ulong GenericMethodPointers { get; init; }

	public long InvokerPointersCount { get; init; }

	public ulong InvokerPointers { get; init; }

	public required IReadOnlyList<CodeGenModule> Modules { get; init; }

	public string Notes { get; init; } = "";
}
