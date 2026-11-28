namespace CppSpy.Core.Il2Cpp;

public readonly record struct MethodDef(int NameIndex, int DeclaringType, int ReturnType, uint ReturnParameterToken, int ParameterStart, int GenericContainerIndex, uint Token, ushort Flags, ushort IFlags, ushort Slot, ushort ParameterCount);
