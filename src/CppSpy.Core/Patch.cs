namespace CppSpy.Core;

public sealed record Patch(long Offset, byte[] Original, byte[] Replacement);
