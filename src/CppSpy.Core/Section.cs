namespace CppSpy.Core;

public sealed record Section(string Name, ulong Addr, ulong Offset, ulong Size, string Type, string Flags)
{
	public bool IsExec => Flags.Contains('X');

	public bool IsAlloc => Flags.Contains('A');

	public bool HasFileData => Type != "NOBITS";
}
