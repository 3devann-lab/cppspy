namespace CppSpy.Core;

public sealed record JniEntry(ulong Addr, string SymbolName, string Description, bool IsOnLoad);
