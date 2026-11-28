namespace CppSpy.Core;

public sealed record DetectedString(ulong Addr, ulong Offset, string Text, StringEncoding Encoding);
