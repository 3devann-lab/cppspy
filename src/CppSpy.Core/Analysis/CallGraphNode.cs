namespace CppSpy.Core.Analysis;

public sealed record CallGraphNode(ulong Addr, string Name, int Depth);
