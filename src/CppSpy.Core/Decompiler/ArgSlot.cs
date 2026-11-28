using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed record ArgSlot(string Name, TypeRef Type, ArgLoc Loc, bool IsThis = false);
