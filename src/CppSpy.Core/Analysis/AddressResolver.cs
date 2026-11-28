using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CppSpy.Core.Analysis;

public static class AddressResolver
{
	public static Result<ulong> Resolve(BinaryImage image, string text)
	{
		text = text.Trim();
		if (text.Length == 0)
		{
			return Result<ulong>.Fail("Enter an address or a name.");
		}
		ulong? num = ByName(image, text);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			return Result<ulong>.Ok(valueOrDefault);
		}
		int num2 = text.LastIndexOf('+');
		if (num2 > 0)
		{
			num = ByName(image, text.Substring(0, num2).Trim());
			if (num.HasValue)
			{
				ulong valueOrDefault2 = num.GetValueOrDefault();
				if (ParseNumber(text.Substring(num2 + 1), out var value))
				{
					return Result<ulong>.Ok(valueOrDefault2 + value);
				}
			}
		}
		if (ParseHex(text, out var value2))
		{
			return Result<ulong>.Ok(value2);
		}
		return Result<ulong>.Fail("'" + text + "' is not an address or a known name.");
	}

	private static ulong? ByName(BinaryImage image, string name)
	{
		Function function = image.Functions.FirstOrDefault((Function f) => Eq(f.Name, name) || Eq(f.DisplayName, name) || Eq(f.UserName, name));
		if (function != null)
		{
			return function.Addr;
		}
		Symbol symbol = image.DefinedSymbols.Concat(image.Exports).FirstOrDefault((Symbol s) => s.Addr != 0L && (Eq(s.Name, name) || Eq(s.DisplayName, name)));
		if ((object)symbol != null)
		{
			return symbol.Addr;
		}
		return image.Imports.FirstOrDefault((Symbol s) => s.PltAddr != 0L && (Eq(s.Name, name) || Eq(s.DisplayName, name)))?.PltAddr;
	}

	private static bool Eq(string? a, string b)
	{
		if (a != null)
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool ParseHex(string s, out ulong value)
	{
		s = s.Trim();
		if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			s = s.Substring(2);
		}
		return ulong.TryParse(s.Replace("_", ""), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
	}

	private static bool ParseNumber(string s, out ulong value)
	{
		s = s.Trim();
		if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return ParseHex(s, out value);
		}
		return ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);
	}

	public static Result<byte[]> ParseHexBytes(string text)
	{
		List<char> list = new List<char>();
		string[] array = text.Split(new char[5] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text2 in array)
		{
			string text3 = (text2.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text2.Substring(2) : text2);
			if (text3.Length % 2 != 0)
			{
				text3 = "0" + text3;
			}
			list.AddRange(text3);
		}
		if (list.Count == 0)
		{
			return Result<byte[]>.Fail("Enter some hex bytes.");
		}
		if (list.Any((char c) => !Uri.IsHexDigit(c)))
		{
			return Result<byte[]>.Fail("Only hex digits are allowed.");
		}
		return Result<byte[]>.Ok(Convert.FromHexString(new string(list.ToArray())));
	}
}
