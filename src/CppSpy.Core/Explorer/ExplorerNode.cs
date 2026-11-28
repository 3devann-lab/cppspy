using System;
using System.Collections.Generic;

namespace CppSpy.Core.Explorer;

public sealed class ExplorerNode
{
	public required NodeKind Kind { get; init; }

	public required string Title { get; init; }

	public string? Detail { get; init; }

	public int Count { get; init; } = -1;

	public object? Tag { get; init; }

	public Func<IReadOnlyList<ExplorerNode>>? Loader { get; init; }

	public bool Expanded { get; init; }

	public bool HasChildren => Loader != null;

	public IReadOnlyList<ExplorerNode> LoadChildren()
	{
		return Loader?.Invoke() ?? Array.Empty<ExplorerNode>();
	}
}
