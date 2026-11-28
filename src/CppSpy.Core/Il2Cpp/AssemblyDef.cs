namespace CppSpy.Core.Il2Cpp;

public readonly record struct AssemblyDef(int ImageIndex, uint Token, int ReferencedAssemblyStart, int ReferencedAssemblyCount, int NameIndex, int CultureIndex, int PublicKeyIndex, uint HashAlg, int HashLen, uint HashFlags, int Major, int Minor, int Build, int Revision);
