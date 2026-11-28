namespace CppSpy.Core;

public sealed record XRef(ulong Src, ulong Dst, XRefKind Kind);
