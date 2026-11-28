namespace CppSpy.Core.Analysis;

public sealed record AntiCheatFinding(int TypeDef, int MethodIndex, AntiCheatSignal Signal, string Detail);
