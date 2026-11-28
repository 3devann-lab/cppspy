using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;

namespace CppSpy.Core.Analysis;

public static partial class JniDetector
{
	public static List<JniEntry> Detect(BinaryImage image)
	{
		List<JniEntry> list = new List<JniEntry>();
		HashSet<ulong> hashSet = new HashSet<ulong>();
		foreach (Symbol item in image.Exports.Concat(image.DefinedSymbols))
		{
			if (item.Kind != SymbolKind.Function || item.Addr == 0L || !hashSet.Add(item.Addr))
			{
				continue;
			}
			string name = item.Name;
			JniEntry jniEntry;
			if (!(name == "JNI_OnLoad"))
			{
				if (name == "JNI_OnUnload")
				{
					jniEntry = new JniEntry(item.Addr, item.Name, "JNI_OnUnload", IsOnLoad: false);
				}
				else
				{
					if (name.StartsWith("Java_", StringComparison.Ordinal))
					{
						string text = DecodeJavaName(name);
						if (text != null)
						{
							jniEntry = new JniEntry(item.Addr, item.Name, text, IsOnLoad: false);
							goto IL_00e9;
						}
					}
					jniEntry = null;
				}
			}
			else
			{
				jniEntry = new JniEntry(item.Addr, item.Name, "JNI_OnLoad: library entry; native methods are usually registered here (RegisterNatives)", IsOnLoad: true);
			}
			goto IL_00e9;
			IL_00e9:
			JniEntry jniEntry2 = jniEntry;
			if ((object)jniEntry2 != null)
			{
				list.Add(jniEntry2);
				Function function = image.FunctionAt(jniEntry2.Addr);
				if (function != null && function.Addr == jniEntry2.Addr)
				{
					function.Note = "JNI: " + jniEntry2.Description;
				}
			}
		}
		list.Sort((JniEntry a, JniEntry b) => a.Addr.CompareTo(b.Addr));
		return list;
	}

	public static string? DecodeJavaName(string symbol)
	{
		if (!symbol.StartsWith("Java_", StringComparison.Ordinal) || symbol.Length <= 5)
		{
			return null;
		}
		string text = symbol.Substring(5);
		string text2 = null;
		for (int i = 0; i + 1 < text.Length; i++)
		{
			bool flag = text[i] == '_' && text[i + 1] == '_';
			if (flag)
			{
				bool flag2 = i + 2 >= text.Length;
				if (!flag2)
				{
					bool flag3;
					switch (text[i + 2])
					{
					case '0':
					case '1':
					case '2':
					case '3':
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					flag2 = !flag3;
				}
				flag = flag2;
			}
			if (flag)
			{
				text2 = text.Substring(i + 2);
				text = text.Substring(0, i);
				break;
			}
		}
		string text3 = Unmangle(text);
		int num = text3.LastIndexOf('/');
		if (num <= 0 || num == text3.Length - 1)
		{
			return null;
		}
		string text4 = text3.Substring(0, num).Replace('/', '.') + "." + text3.Substring(num + 1);
		if (text2 != null)
		{
			return text4 + "(" + Unmangle(text2).Replace('/', '.') + ")";
		}
		return text4;
	}

	private static string Unmangle(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			if (c != '_' || i + 1 >= s.Length)
			{
				stringBuilder.Append(c);
				continue;
			}
			switch (s[i + 1])
			{
			case '1':
				stringBuilder.Append('_');
				i++;
				continue;
			case '2':
				stringBuilder.Append(';');
				i++;
				continue;
			case '3':
				stringBuilder.Append('[');
				i++;
				continue;
			case '0':
			{
				if (i + 5 < s.Length && int.TryParse(s.AsSpan(i + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
				{
					stringBuilder.Append((char)result);
					i += 5;
					continue;
				}
				break;
			}
			}
			stringBuilder.Append('/');
		}
		return stringBuilder.ToString();
	}

	[GeneratedRegex("^\\((?:\\[*(?:[BCDFIJSZ]|L[\\w/$]+;))*\\)\\[*(?:[BCDFIJSZV]|L[\\w/$]+;)$")]
	private static partial Regex SignaturePattern();

	public static List<DetectedString> SignatureStrings(BinaryImage image)
	{
		return image.Strings.Where((DetectedString s) => s.Text.Length >= 3 && SignaturePattern().IsMatch(s.Text)).ToList();
	}
}
