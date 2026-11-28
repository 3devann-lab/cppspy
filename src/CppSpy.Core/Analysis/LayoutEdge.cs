namespace CppSpy.Core.Analysis;

public sealed record LayoutEdge(ulong From, ulong To, EdgeKind Kind, bool IsBack, int Lane);
