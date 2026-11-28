namespace CppSpy.Core;

public sealed record Segment(string Type, ulong Addr, ulong Offset, ulong FileSize, ulong MemSize, string Flags);
