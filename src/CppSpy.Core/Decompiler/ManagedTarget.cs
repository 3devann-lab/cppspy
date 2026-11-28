namespace CppSpy.Core.Decompiler;

public sealed record ManagedTarget(int MethodIndex, int GenericIndex = -1) : CallTarget();
