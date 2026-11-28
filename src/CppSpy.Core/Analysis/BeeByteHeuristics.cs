using System;
using System.Linq;
using System.Text.RegularExpressions;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Analysis;

public static class BeeByteHeuristics
{
	private static readonly Regex Garbled = new Regex("^[A-Z]{6,}$", RegexOptions.Compiled);

	public static bool LooksGarbled(string name)
	{
		return Garbled.IsMatch(name);
	}

	public static bool LooksObfuscated(Il2CppProgram p)
	{
		if (p.Images.Any((ImageInfo im) => im.Name.Contains("beebyte", StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		for (int num = 0; num < p.Types.Length; num++)
		{
			if (p.Types[num].Namespace.Contains("beebyte", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		int num2 = 0;
		int num3 = 0;
		FieldDef[] fields = p.Meta.Fields;
		foreach (FieldDef fieldDef in fields)
		{
			if (num2 >= 2000)
			{
				break;
			}
			num2++;
			if (LooksGarbled(p.Meta.GetString(fieldDef.NameIndex)))
			{
				num3++;
			}
		}
		if (num2 >= 8)
		{
			return num3 * 100 / num2 >= 15;
		}
		return false;
	}

	public static string NameFor(TypeRef t, Il2CppProgram p)
	{
		if (t.TypeDef >= 0)
		{
			return LowerFirst(TypeTable.StripArity(p.Types[t.TypeDef].Name));
		}
		switch (t.Code)
		{
		case 4:
		case 5:
		case 6:
		case 7:
		case 8:
		case 9:
		case 10:
		case 11:
		case 24:
		case 25:
			return "num";
		case 12:
		case 13:
			return "num";
		case 2:
			return "flag";
		case 3:
			return "ch";
		case 14:
			return "text";
		case 20:
		case 29:
			return "array";
		default:
			return "value";
		}
	}

	private static string LowerFirst(string s)
	{
		if (s.Length != 0)
		{
			return char.ToLowerInvariant(s[0]) + s.Substring(1);
		}
		return s;
	}
}
