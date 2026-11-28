namespace CppSpy.App.Views;

public sealed record SymbolRow(string Name, string Demangled, string Library, string Plt, string Got, string Address, string Size, string Kind, ulong Target);
