namespace CppSpy.Core.Il2Cpp;

public readonly record struct ImageDef(int NameIndex, int AssemblyIndex, int TypeStart, uint TypeCount, int ExportedTypeStart, uint ExportedTypeCount, int EntryPointIndex, uint Token, int CustomAttributeStart, uint CustomAttributeCount);
