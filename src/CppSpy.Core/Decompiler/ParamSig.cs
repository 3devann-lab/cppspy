using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed record ParamSig(string Name, TypeRef Type, bool ByRef, bool IsOut);
