using System.Collections.Generic;

namespace CppSpy.Core.Analysis;

public sealed record GraphLayoutResult(IReadOnlyList<LayoutNode> Nodes, IReadOnlyList<LayoutEdge> Edges, double Width, double Height);
