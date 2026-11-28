namespace CppSpy.Core.Analysis;

public sealed record SearchHit(HitKind Kind, ulong Addr, string Text);
