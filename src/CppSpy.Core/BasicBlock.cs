using System;
using System.Collections.Generic;

namespace CppSpy.Core;

public sealed record BasicBlock(ulong Start, ulong End, IReadOnlyList<BlockEdge> Edges)
{
	public IReadOnlyList<Instruction> Instructions { get; init; } = Array.Empty<Instruction>();
}
