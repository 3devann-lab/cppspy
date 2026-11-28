namespace CppSpy.Core.Decompiler;

public sealed record VirtualTarget(int MethodIndex, bool Interface) : CallTarget();
