using System.Collections.Generic;

namespace CppSpy.Core.Analysis;

public sealed record CallGraphResult(IReadOnlyList<CallGraphNode> Nodes, IReadOnlyList<CallGraphEdge> Edges);
