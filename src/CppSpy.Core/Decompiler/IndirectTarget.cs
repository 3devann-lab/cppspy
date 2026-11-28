namespace CppSpy.Core.Decompiler;

public sealed record IndirectTarget(Expr Address) : CallTarget();
