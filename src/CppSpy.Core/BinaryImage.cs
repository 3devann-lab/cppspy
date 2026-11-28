using System;
using System.Collections.Generic;
using System.Linq;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core;

public sealed class BinaryImage
{
	private List<Function> _functions = new List<Function>();

	private List<DetectedString> _strings = new List<DetectedString>();

	private Dictionary<ulong, DetectedString>? _stringsByAddr;

	private Function[]? _sortedFunctions;

	public required string Path { get; init; }

	public string Arch { get; init; } = "arm64-v8a";

	public ulong BaseAddr { get; init; }

	public string? SoName { get; init; }

	public required IReadOnlyList<Section> Sections { get; init; }

	public required IReadOnlyList<Segment> Segments { get; init; }

	public required IReadOnlyList<Symbol> Imports { get; init; }

	public required IReadOnlyList<Symbol> Exports { get; init; }

	public string Sha256 { get; init; } = "";

	public IReadOnlyList<string> Libraries { get; init; } = Array.Empty<string>();

	public required byte[] Raw { get; init; }

	public IReadOnlyList<Symbol> DefinedSymbols { get; init; } = Array.Empty<Symbol>();

	public RelocationTable Relocations { get; init; } = RelocationTable.Empty;

	public IReadOnlyDictionary<ulong, Symbol> GotSlots { get; init; } = new Dictionary<ulong, Symbol>();

	public Il2CppProgram? Il2Cpp { get; set; }

	public Func<ulong, string?>? Labeler { get; set; }

	public List<Function> Functions
	{
		get
		{
			return _functions;
		}
		set
		{
			_functions = value;
			_sortedFunctions = null;
		}
	}

	public List<DetectedString> Strings
	{
		get
		{
			return _strings;
		}
		set
		{
			_strings = value;
			_stringsByAddr = null;
		}
	}

	public XRefIndex XRefs { get; set; } = new XRefIndex();

	public List<JniEntry> JniEntries { get; set; } = new List<JniEntry>();

	public List<Patch> Patches { get; } = new List<Patch>();

	public Dictionary<ulong, string> Comments { get; } = new Dictionary<ulong, string>();

	public void InvalidateIndexes()
	{
		_stringsByAddr = null;
		_sortedFunctions = null;
	}

	public ulong? VaddrToOffset(ulong addr)
	{
		foreach (Segment segment in Segments)
		{
			if (segment.Type == "LOAD" && addr >= segment.Addr && addr < segment.Addr + segment.FileSize)
			{
				return segment.Offset + (addr - segment.Addr);
			}
		}
		return null;
	}

	public ulong? OffsetToVaddr(ulong offset)
	{
		foreach (Segment segment in Segments)
		{
			if (segment.Type == "LOAD" && offset >= segment.Offset && offset < segment.Offset + segment.FileSize)
			{
				return segment.Addr + (offset - segment.Offset);
			}
		}
		return null;
	}

	public ReadOnlyMemory<byte>? ReadAt(ulong addr, int size)
	{
		ulong? num = VaddrToOffset(addr);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault < (ulong)Raw.Length)
			{
				int length = (int)Math.Min((ulong)size, (ulong)Raw.Length - valueOrDefault);
				return new ReadOnlyMemory<byte>(Raw, (int)valueOrDefault, length);
			}
		}
		return null;
	}

	public Function? FunctionAt(ulong addr)
	{
		Function[] array = _sortedFunctions ?? (_sortedFunctions = Functions.OrderBy((Function f) => f.Addr).ToArray());
		int num = 0;
		int num2 = array.Length - 1;
		int num3 = -1;
		while (num <= num2)
		{
			int num4 = num + num2 >>> 1;
			if (array[num4].Addr <= addr)
			{
				num3 = num4;
				num = num4 + 1;
			}
			else
			{
				num2 = num4 - 1;
			}
		}
		if (num3 < 0 || (!array[num3].Contains(addr) && array[num3].Addr != addr))
		{
			return null;
		}
		return array[num3];
	}

	public Section? SectionAt(ulong addr)
	{
		return Sections.FirstOrDefault((Section s) => s.IsAlloc && addr >= s.Addr && addr < s.Addr + s.Size);
	}

	public DetectedString? StringAt(ulong addr)
	{
		if (_stringsByAddr == null)
		{
			_stringsByAddr = (from s in Strings
				group s by s.Addr).ToDictionary((IGrouping<ulong, DetectedString> g) => g.Key, (IGrouping<ulong, DetectedString> g) => g.First());
		}
		return _stringsByAddr.GetValueOrDefault(addr);
	}

	public string? Describe(ulong addr)
	{
		string text = Labeler?.Invoke(addr);
		if (text != null)
		{
			return text;
		}
		Function function = FunctionAt(addr);
		if (function != null)
		{
			if (addr != function.Addr)
			{
				return $"{function.DisplayName}+0x{addr - function.Addr:X}";
			}
			return function.DisplayName;
		}
		DetectedString detectedString = StringAt(addr);
		if ((object)detectedString != null)
		{
			return "\"" + Preview(detectedString.Text) + "\"";
		}
		if (GotSlots.TryGetValue(addr, out Symbol value))
		{
			return value.DisplayName + "@GOT";
		}
		Section section = SectionAt(addr);
		if ((object)section != null)
		{
			string name = section.Name;
			if (name != null && name.Length > 0)
			{
				return $"{section.Name}+0x{addr - section.Addr:X}";
			}
		}
		return null;
	}

	private static string Preview(string text)
	{
		string text2 = text.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
		if (text2.Length > 60)
		{
			return text2.Substring(0, 60) + "...";
		}
		return text2;
	}
}
