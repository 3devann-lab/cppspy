namespace CppSpy.Core;

public sealed record Symbol(string Name, ulong Addr, ulong Size, SymbolKind Kind)
{
	public string? Demangled { get; set; }

	public string DisplayName => Demangled ?? Name;

	public string? Library { get; init; }

	public ulong GotAddr { get; init; }

	public ulong PltAddr { get; set; }
}
