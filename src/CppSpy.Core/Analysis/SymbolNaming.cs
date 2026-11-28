using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Analysis;

public static class SymbolNaming
{
	public static void ApplyDemangling(BinaryImage image, IDemangler? demangler)
	{
		if (demangler == null)
		{
			return;
		}
		List<string> list = (from n in image.Functions.Select((Function f) => f.Name).Concat(image.Imports.Select((Symbol s) => s.Name)).Concat(image.DefinedSymbols.Select((Symbol s) => s.Name))
			where n.StartsWith("_Z", StringComparison.Ordinal)
			select n).Distinct().ToList();
		if (list.Count == 0)
		{
			return;
		}
		IReadOnlyList<string> readOnlyList = demangler.Demangle(list);
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		for (int num = 0; num < list.Count; num++)
		{
			string text = readOnlyList[num];
			if (text != null)
			{
				dictionary[list[num]] = text;
			}
		}
		foreach (Function function in image.Functions)
		{
			if (dictionary.TryGetValue(function.Name, out var value))
			{
				function.Demangled = value;
			}
		}
		foreach (Symbol item in image.Imports.Concat(image.DefinedSymbols))
		{
			if (dictionary.TryGetValue(item.Name, out var value2))
			{
				item.Demangled = value2;
			}
		}
	}
}
