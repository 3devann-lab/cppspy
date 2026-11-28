namespace CppSpy.Core.Analysis;

public sealed record CallGraphEdge(ulong Caller, ulong Callee);
