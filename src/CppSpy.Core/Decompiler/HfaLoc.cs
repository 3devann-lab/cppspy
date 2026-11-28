namespace CppSpy.Core.Decompiler;

public sealed record HfaLoc(int FirstReg, int Count, bool IsDouble) : ArgLoc();
