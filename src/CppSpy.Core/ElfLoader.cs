using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace CppSpy.Core;

public static class ElfLoader
{
	private readonly record struct RawSection(uint NameOff, uint Type, ulong Flags, ulong Addr, ulong Offset, ulong Size, uint Link, uint Info);

	private readonly record struct RawSym(string Name, int Type, int Bind, ushort Shndx, ulong Value, ulong Size)
	{
		public SymbolKind Kind
		{
			get
			{
				switch (Type)
				{
				case 2:
				case 10:
					return SymbolKind.Function;
				case 1:
					return SymbolKind.Object;
				default:
					return SymbolKind.Other;
				}
			}
		}
	}

	private readonly record struct DynamicInfo(ulong SymTabVaddr, ulong StrTabVaddr, ulong StrTabSize, ulong HashVaddr, ulong GnuHashVaddr, ulong RelaVaddr, ulong RelaSize, ulong JmpRelVaddr, ulong PltRelSize, List<ulong> NeededOffsets, ulong? SonameOffset);

	private const ushort EM_AARCH64 = 183;

	private const uint SHT_SYMTAB = 2u;

	private const uint SHT_RELA = 4u;

	private const uint SHT_DYNAMIC = 6u;

	private const uint SHT_DYNSYM = 11u;

	private const uint SHT_GNU_VERNEED = 1879048190u;

	private const uint SHT_GNU_VERSYM = 1879048191u;

	private const long DT_NEEDED = 1L;

	private const long DT_SONAME = 14L;

	private const long DT_HASH = 4L;

	private const long DT_STRTAB = 5L;

	private const long DT_SYMTAB = 6L;

	private const long DT_RELA = 7L;

	private const long DT_RELASZ = 8L;

	private const long DT_RELAENT = 9L;

	private const long DT_STRSZ = 10L;

	private const long DT_SYMENT = 11L;

	private const long DT_JMPREL = 23L;

	private const long DT_PLTRELSZ = 2L;

	private const long DT_GNU_HASH = 1879047925L;

	private const uint R_AARCH64_ABS64 = 257u;

	private const uint R_AARCH64_GLOB_DAT = 1025u;

	private const uint R_AARCH64_JUMP_SLOT = 1026u;

	private const uint R_AARCH64_RELATIVE = 1027u;

	private const int MaxSymbols = 2000000;

	public static Result<BinaryImage> Load(string path)
	{
		byte[] raw;
		try
		{
			raw = File.ReadAllBytes(path);
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			return Result<BinaryImage>.Fail("Cannot read '" + path + "': " + ex.Message);
		}
		return Load(raw, path);
	}

	public static Result<BinaryImage> Load(byte[] raw, string path)
	{
		try
		{
			return Parse(raw, path);
		}
		catch (Exception ex) when (((ex is ArgumentOutOfRangeException || ex is OverflowException || ex is InvalidDataException) ? 1 : 0) != 0)
		{
			return Result<BinaryImage>.Fail("Malformed ELF: " + ex.Message);
		}
	}

	private static Result<BinaryImage> Parse(byte[] raw, string path)
	{
		if (raw.Length < 64 || raw[0] != 127 || raw[1] != 69 || raw[2] != 76 || raw[3] != 70)
		{
			return Result<BinaryImage>.Fail("Not an ELF file.");
		}
		if (raw[4] != 2)
		{
			return Result<BinaryImage>.Fail("Only 64-bit ELF files are supported.");
		}
		if (raw[5] != 1)
		{
			return Result<BinaryImage>.Fail("Only little-endian ELF files are supported.");
		}
		ushort num = U16(raw, 18);
		if (num != 183)
		{
			return Result<BinaryImage>.Fail($"Unsupported architecture (e_machine={num}); expected AArch64 (183).");
		}
		ulong num2 = U64(raw, 32);
		ulong num3 = U64(raw, 40);
		int num4 = U16(raw, 54);
		int num5 = U16(raw, 56);
		int num6 = U16(raw, 58);
		int num7 = U16(raw, 60);
		int num8 = U16(raw, 62);
		List<Segment> list = new List<Segment>();
		if (num2 != 0L && num5 > 0)
		{
			if (num4 < 56)
			{
				throw new InvalidDataException("program header entry too small");
			}
			for (int i = 0; i < num5; i++)
			{
				int num9 = Checked(num2 + (ulong)((long)i * (long)num4), 56, raw.Length);
				uint t = U32(raw, num9);
				uint f = U32(raw, num9 + 4);
				list.Add(new Segment(SegmentTypeName(t), U64(raw, num9 + 16), U64(raw, num9 + 8), U64(raw, num9 + 32), U64(raw, num9 + 40), SegmentFlags(f)));
			}
		}
		List<RawSection> list2 = new List<RawSection>();
		if (num3 != 0L && num7 > 0)
		{
			if (num6 < 64)
			{
				throw new InvalidDataException("section header entry too small");
			}
			for (int j = 0; j < num7; j++)
			{
				int num10 = Checked(num3 + (ulong)((long)j * (long)num6), 64, raw.Length);
				list2.Add(new RawSection(U32(raw, num10), U32(raw, num10 + 4), U64(raw, num10 + 8), U64(raw, num10 + 16), U64(raw, num10 + 24), U64(raw, num10 + 32), U32(raw, num10 + 40), U32(raw, num10 + 44)));
			}
		}
		List<Section> list3 = new List<Section>();
		RawSection? rawSection = ((num8 < list2.Count) ? new RawSection?(list2[num8]) : ((RawSection?)null));
		foreach (RawSection item2 in list2)
		{
			object obj;
			if (rawSection.HasValue)
			{
				RawSection valueOrDefault = rawSection.GetValueOrDefault();
				obj = ReadCString(raw, valueOrDefault.Offset + item2.NameOff, valueOrDefault.Offset + valueOrDefault.Size);
			}
			else
			{
				obj = "";
			}
			string name = (string)obj;
			list3.Add(new Section(name, item2.Addr, item2.Offset, item2.Size, SectionTypeName(item2.Type), SectionFlags(item2.Flags)));
		}
		if (!list3.Any((Section s) => s.IsExec && s.IsAlloc && s.HasFileData && s.Size != 0))
		{
			int num11 = 0;
			foreach (Segment item3 in list.Where((Segment s) => s.Type == "LOAD" && s.Flags.Contains('X') && s.FileSize != 0))
			{
				list3.Add(new Section((num11++ == 0) ? ".text" : $".text.{num11 - 1}", item3.Addr, item3.Offset, item3.FileSize, "PROGBITS", SegFlags(item3)));
			}
		}
		if (!list3.Any((Section s) => s.IsAlloc && !s.IsExec && s.HasFileData && s.Size != 0))
		{
			int num12 = 0;
			foreach (Segment item4 in list.Where((Segment s) => s.Type == "LOAD" && !s.Flags.Contains('X') && s.FileSize != 0))
			{
				list3.Add(new Section((num12++ == 0) ? ".data" : $".data.{num12 - 1}", item4.Addr, item4.Offset, item4.FileSize, "PROGBITS", SegFlags(item4)));
			}
		}
		if (!list3.Any((Section s) => s.Name == ".eh_frame"))
		{
			Segment segment = list.FirstOrDefault((Segment s) => s.Type == "GNU_EH_FRAME");
			if ((object)segment != null && segment.FileSize != 0)
			{
				list3.Add(new Section(".eh_frame", segment.Addr, segment.Offset, segment.FileSize, "PROGBITS", "A"));
			}
		}
		DynamicInfo? dynamicInfo = ParseDynamicSegment(raw, list);
		List<RawSym> list4 = new List<RawSym>();
		for (int num13 = 0; num13 < list2.Count; num13++)
		{
			RawSection rawSection2 = list2[num13];
			if (rawSection2.Type == 11 && rawSection2.Link < list2.Count)
			{
				list4 = ReadSymbols(raw, rawSection2.Offset, rawSection2.Size / 24, list2[(int)rawSection2.Link].Offset, list2[(int)rawSection2.Link].Size);
				break;
			}
		}
		if (list4.Count == 0 && dynamicInfo.HasValue)
		{
			DynamicInfo valueOrDefault2 = dynamicInfo.GetValueOrDefault();
			if (valueOrDefault2.SymTabVaddr != 0L && valueOrDefault2.StrTabVaddr != 0L)
			{
				ulong? num14 = VaddrToFileOffset(list, valueOrDefault2.SymTabVaddr);
				if (num14.HasValue)
				{
					ulong valueOrDefault3 = num14.GetValueOrDefault();
					num14 = VaddrToFileOffset(list, valueOrDefault2.StrTabVaddr);
					if (num14.HasValue)
					{
						ulong valueOrDefault4 = num14.GetValueOrDefault();
						ulong num15 = SymbolCountFromHash(raw, list, valueOrDefault2);
						if (num15 != 0)
						{
							list4 = ReadSymbols(raw, valueOrDefault3, num15, valueOrDefault4, valueOrDefault2.StrTabSize);
						}
					}
				}
			}
		}
		Dictionary<ushort, string> dictionary = new Dictionary<ushort, string>();
		ushort[] array = Array.Empty<ushort>();
		foreach (RawSection item5 in list2)
		{
			if (item5.Type == 1879048191)
			{
				int num16 = (int)Math.Min(item5.Size / 2, 2000000uL);
				array = new ushort[num16];
				for (int num17 = 0; num17 < num16; num17++)
				{
					array[num17] = U16(raw, Checked(item5.Offset + (ulong)((long)num17 * 2L), 2, raw.Length));
				}
			}
			else if (item5.Type == 1879048190 && item5.Link < list2.Count)
			{
				ReadVerNeeds(raw, item5, list2[(int)item5.Link], dictionary);
			}
		}
		Dictionary<ulong, int> dictionary2 = new Dictionary<ulong, int>();
		List<ulong> list5 = new List<ulong>();
		List<ulong> list6 = new List<ulong>();
		bool flag = false;
		foreach (RawSection item6 in list2)
		{
			if (item6.Type == 4)
			{
				flag = true;
				ProcessRelocations(raw, item6.Offset, item6.Size / 24, list4, list5, list6, dictionary2);
			}
		}
		if (!flag && dynamicInfo.HasValue)
		{
			DynamicInfo valueOrDefault5 = dynamicInfo.GetValueOrDefault();
			if (valueOrDefault5.RelaVaddr != 0L)
			{
				ulong? num14 = VaddrToFileOffset(list, valueOrDefault5.RelaVaddr);
				if (num14.HasValue)
				{
					ulong valueOrDefault6 = num14.GetValueOrDefault();
					ProcessRelocations(raw, valueOrDefault6, valueOrDefault5.RelaSize / 24, list4, list5, list6, dictionary2);
				}
			}
			if (valueOrDefault5.JmpRelVaddr != 0L)
			{
				ulong? num14 = VaddrToFileOffset(list, valueOrDefault5.JmpRelVaddr);
				if (num14.HasValue)
				{
					ulong valueOrDefault7 = num14.GetValueOrDefault();
					ProcessRelocations(raw, valueOrDefault7, valueOrDefault5.PltRelSize / 24, list4, list5, list6, dictionary2);
				}
			}
		}
		Dictionary<int, ulong> dictionary3 = new Dictionary<int, ulong>();
		ulong key;
		int value;
		foreach (KeyValuePair<ulong, int> item7 in dictionary2)
		{
			item7.Deconstruct(out key, out value);
			ulong num18 = key;
			int key2 = value;
			if (!dictionary3.TryGetValue(key2, out var value2) || num18 < value2)
			{
				dictionary3[key2] = num18;
			}
		}
		List<Symbol> list7 = new List<Symbol>();
		List<Symbol> list8 = new List<Symbol>();
		List<Symbol> list9 = new List<Symbol>();
		Dictionary<int, Symbol> dictionary4 = new Dictionary<int, Symbol>();
		for (int num19 = 1; num19 < list4.Count; num19++)
		{
			RawSym rawSym = list4[num19];
			bool flag2 = rawSym.Name.Length == 0;
			if (!flag2)
			{
				value = rawSym.Type;
				bool flag3 = (uint)(value - 3) <= 1u;
				flag2 = flag3;
			}
			if (flag2)
			{
				continue;
			}
			if (rawSym.Shndx == 0)
			{
				string library = null;
				if (num19 < array.Length && dictionary.TryGetValue((ushort)(array[num19] & 0x7FFF), out var value3))
				{
					library = value3;
				}
				Symbol symbol = new Symbol(rawSym.Name, 0uL, 0uL, rawSym.Kind)
				{
					Library = library,
					GotAddr = dictionary3.GetValueOrDefault(num19)
				};
				list7.Add(symbol);
				dictionary4[num19] = symbol;
			}
			else
			{
				Symbol item = new Symbol(rawSym.Name, rawSym.Value, rawSym.Size, rawSym.Kind);
				list9.Add(item);
				value = rawSym.Bind;
				if ((uint)(value - 1) <= 1u)
				{
					list8.Add(item);
				}
			}
		}
		Dictionary<ulong, Symbol> dictionary5 = new Dictionary<ulong, Symbol>();
		foreach (KeyValuePair<ulong, int> item8 in dictionary2)
		{
			item8.Deconstruct(out key, out value);
			ulong key3 = key;
			int key4 = value;
			if (dictionary4.TryGetValue(key4, out var value4))
			{
				dictionary5[key3] = value4;
			}
		}
		foreach (RawSection item9 in list2)
		{
			if (item9.Type != 2 || item9.Link >= list2.Count)
			{
				continue;
			}
			RawSection rawSection3 = list2[(int)item9.Link];
			foreach (RawSym item10 in ReadSymbols(raw, item9.Offset, item9.Size / 24, rawSection3.Offset, rawSection3.Size).Skip(1))
			{
				bool flag2 = item10.Name.Length == 0 || item10.Shndx == 0;
				if (!flag2)
				{
					value = item10.Type;
					bool flag3 = (uint)(value - 3) <= 1u;
					flag2 = flag3;
				}
				if (!flag2)
				{
					list9.Add(new Symbol(item10.Name, item10.Value, item10.Size, item10.Kind));
				}
			}
		}
		List<string> list10 = new List<string>();
		string soName = null;
		bool flag4 = false;
		foreach (RawSection item11 in list2)
		{
			if (item11.Type != 6 || item11.Link >= list2.Count)
			{
				continue;
			}
			flag4 = true;
			RawSection rawSection4 = list2[(int)item11.Link];
			for (ulong num20 = 0uL; num20 < item11.Size / 16; num20++)
			{
				int num21 = Checked(item11.Offset + num20 * 16, 16, raw.Length);
				long num22 = (long)U64(raw, num21);
				ulong num23 = U64(raw, num21 + 8);
				if (num22 == 0L)
				{
					break;
				}
				if ((num22 == 1 || num22 == 14) ? true : false)
				{
					string text = ReadCString(raw, rawSection4.Offset + num23, rawSection4.Offset + rawSection4.Size);
					if (num22 == 1)
					{
						list10.Add(text);
					}
					else
					{
						soName = text;
					}
				}
			}
		}
		if (!flag4 && dynamicInfo.HasValue)
		{
			DynamicInfo valueOrDefault8 = dynamicInfo.GetValueOrDefault();
			if (valueOrDefault8.StrTabVaddr != 0L)
			{
				ulong? num14 = VaddrToFileOffset(list, valueOrDefault8.StrTabVaddr);
				if (num14.HasValue)
				{
					ulong valueOrDefault9 = num14.GetValueOrDefault();
					foreach (ulong neededOffset in valueOrDefault8.NeededOffsets)
					{
						list10.Add(ReadCString(raw, valueOrDefault9 + neededOffset, valueOrDefault9 + valueOrDefault8.StrTabSize));
					}
					num14 = valueOrDefault8.SonameOffset;
					if (num14.HasValue)
					{
						ulong valueOrDefault10 = num14.GetValueOrDefault();
						soName = ReadCString(raw, valueOrDefault9 + valueOrDefault10, valueOrDefault9 + valueOrDefault8.StrTabSize);
					}
				}
			}
		}
		ulong baseAddr = (from s in list
			where s.Type == "LOAD"
			select s.Addr).DefaultIfEmpty(0uL).Min();
		return Result<BinaryImage>.Ok(new BinaryImage
		{
			Path = path,
			BaseAddr = baseAddr,
			SoName = soName,
			Sections = list3,
			Segments = list,
			Imports = list7,
			Exports = list8,
			DefinedSymbols = list9,
			GotSlots = dictionary5,
			Relocations = ((list5.Count == 0) ? RelocationTable.Empty : new RelocationTable(list5.ToArray(), list6.ToArray())),
			Libraries = list10,
			Raw = raw,
			Sha256 = Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant()
		});
		static string SegFlags(Segment seg)
		{
			return "A" + (seg.Flags.Contains('W') ? "W" : "") + (seg.Flags.Contains('X') ? "X" : "");
		}
	}

	private static List<RawSym> ReadSymbols(byte[] raw, ulong symtabOffset, ulong count, ulong strtabOffset, ulong strtabSize)
	{
		if (count > 2000000)
		{
			throw new InvalidDataException("implausible symbol count");
		}
		List<RawSym> list = new List<RawSym>((int)count);
		for (ulong num = 0uL; num < count; num++)
		{
			int num2 = Checked(symtabOffset + num * 24, 24, raw.Length);
			uint num3 = U32(raw, num2);
			byte b = raw[num2 + 4];
			ushort shndx = U16(raw, num2 + 6);
			string name = ((num == 0L) ? "" : ReadCString(raw, strtabOffset + num3, strtabOffset + strtabSize));
			list.Add(new RawSym(name, b & 0xF, b >> 4, shndx, U64(raw, num2 + 8), U64(raw, num2 + 16)));
		}
		return list;
	}

	private static DynamicInfo? ParseDynamicSegment(byte[] raw, List<Segment> segments)
	{
		Segment segment = segments.FirstOrDefault((Segment s) => s.Type == "DYNAMIC");
		if ((object)segment == null || segment.FileSize == 0L)
		{
			return null;
		}
		ulong symTabVaddr = 0uL;
		ulong strTabVaddr = 0uL;
		ulong strTabSize = 0uL;
		ulong hashVaddr = 0uL;
		ulong gnuHashVaddr = 0uL;
		ulong relaVaddr = 0uL;
		ulong relaSize = 0uL;
		ulong jmpRelVaddr = 0uL;
		ulong pltRelSize = 0uL;
		List<ulong> list = new List<ulong>();
		ulong? sonameOffset = null;
		ulong num = segment.FileSize / 16;
		if (num > 10000)
		{
			throw new InvalidDataException("implausible .dynamic entry count");
		}
		for (ulong num2 = 0uL; num2 < num; num2++)
		{
			int num3 = Checked(segment.Offset + num2 * 16, 16, raw.Length);
			long num4 = (long)U64(raw, num3);
			ulong num5 = U64(raw, num3 + 8);
			if (num4 == 0L)
			{
				break;
			}
			long num6 = num4 - 1;
			if ((ulong)num6 <= 13uL)
			{
				switch (num6)
				{
				case 5L:
					symTabVaddr = num5;
					continue;
				case 4L:
					strTabVaddr = num5;
					continue;
				case 9L:
					strTabSize = num5;
					continue;
				case 3L:
					hashVaddr = num5;
					continue;
				case 6L:
					relaVaddr = num5;
					continue;
				case 7L:
					relaSize = num5;
					continue;
				case 1L:
					pltRelSize = num5;
					continue;
				case 0L:
					list.Add(num5);
					continue;
				case 13L:
					sonameOffset = num5;
					continue;
				case 2L:
				case 8L:
				case 10L:
				case 11L:
				case 12L:
					continue;
				}
			}
			switch (num4)
			{
			case 1879047925L:
				gnuHashVaddr = num5;
				break;
			case 23L:
				jmpRelVaddr = num5;
				break;
			}
		}
		return new DynamicInfo(symTabVaddr, strTabVaddr, strTabSize, hashVaddr, gnuHashVaddr, relaVaddr, relaSize, jmpRelVaddr, pltRelSize, list, sonameOffset);
	}

	private static ulong? VaddrToFileOffset(List<Segment> segments, ulong vaddr)
	{
		foreach (Segment segment in segments)
		{
			if (segment.Type == "LOAD" && vaddr >= segment.Addr && vaddr < segment.Addr + segment.FileSize)
			{
				return segment.Offset + (vaddr - segment.Addr);
			}
		}
		return null;
	}

	private static ulong SymbolCountFromHash(byte[] raw, List<Segment> segments, DynamicInfo dyn)
	{
		if (dyn.HashVaddr != 0L)
		{
			ulong? num = VaddrToFileOffset(segments, dyn.HashVaddr);
			if (num.HasValue)
			{
				ulong valueOrDefault = num.GetValueOrDefault();
				int num2 = Checked(valueOrDefault, 8, raw.Length);
				return U32(raw, num2 + 4);
			}
		}
		if (dyn.GnuHashVaddr != 0L)
		{
			ulong? num = VaddrToFileOffset(segments, dyn.GnuHashVaddr);
			if (num.HasValue)
			{
				ulong valueOrDefault2 = num.GetValueOrDefault();
				int num3 = Checked(valueOrDefault2, 16, raw.Length);
				uint num4 = U32(raw, num3);
				uint num5 = U32(raw, num3 + 4);
				uint num6 = U32(raw, num3 + 8);
				ulong num7 = valueOrDefault2 + 16 + num6 * 8;
				ulong num8 = num7 + num4 * 4;
				uint num9 = 0u;
				for (uint num10 = 0u; num10 < num4; num10++)
				{
					uint num11 = U32(raw, Checked(num7 + num10 * 4, 4, raw.Length));
					if (num11 > num9)
					{
						num9 = num11;
					}
				}
				if (num9 < num5)
				{
					return num5;
				}
				uint num12 = num9;
				int num13 = 0;
				while (num13 < 2000000 && (U32(raw, Checked(num8 + (ulong)((long)(num12 - num5) * 4L), 4, raw.Length)) & 1) == 0)
				{
					num13++;
					num12++;
				}
				return num12 + 1;
			}
		}
		return 0uL;
	}

	private static void ProcessRelocations(byte[] raw, ulong offset, ulong count, List<RawSym> dynSyms, List<ulong> relocSlots, List<ulong> relocValues, Dictionary<ulong, int> gotSlotToSym)
	{
		if (count > 20000000)
		{
			throw new InvalidDataException("implausible relocation count");
		}
		for (ulong num = 0uL; num < count; num++)
		{
			int num2 = Checked(offset + num * 24, 24, raw.Length);
			ulong num3 = U64(raw, num2);
			ulong num4 = U64(raw, num2 + 8);
			uint num5 = (uint)(num4 & 0xFFFFFFFFu);
			int num6 = (int)(num4 >> 32);
			bool flag;
			if (num5 == 1027)
			{
				relocSlots.Add(num3);
				relocValues.Add(U64(raw, num2 + 16));
			}
			else
			{
				flag = ((num5 == 257 || num5 == 1025) ? true : false);
				if (flag && num6 > 0 && num6 < dynSyms.Count && dynSyms[num6].Shndx != 0)
				{
					relocSlots.Add(num3);
					relocValues.Add(dynSyms[num6].Value + U64(raw, num2 + 16));
				}
			}
			flag = ((num5 == 257 || num5 - 1025 <= 1) ? true : false);
			if (flag && num6 > 0 && num6 < dynSyms.Count && dynSyms[num6].Shndx == 0)
			{
				gotSlotToSym.TryAdd(num3, num6);
			}
		}
	}

	private static void ReadVerNeeds(byte[] raw, RawSection verneed, RawSection strtab, Dictionary<ushort, string> map)
	{
		ulong num = verneed.Offset;
		for (uint num2 = 0u; num2 < verneed.Info && num2 < 4096; num2++)
		{
			int num3 = Checked(num, 16, raw.Length);
			ushort num4 = U16(raw, num3 + 2);
			string value = ReadCString(raw, strtab.Offset + U32(raw, num3 + 4), strtab.Offset + strtab.Size);
			uint num5 = U32(raw, num3 + 8);
			uint num6 = U32(raw, num3 + 12);
			ulong num7 = num + num5;
			for (int i = 0; i < num4; i++)
			{
				int num8 = Checked(num7, 16, raw.Length);
				map[U16(raw, num8 + 6)] = value;
				uint num9 = U32(raw, num8 + 12);
				if (num9 == 0)
				{
					break;
				}
				num7 += num9;
			}
			if (num6 != 0)
			{
				num += num6;
				continue;
			}
			break;
		}
	}

	private static int Checked(ulong offset, int length, int total)
	{
		if (offset > (ulong)total || (ulong)((long)offset + (long)length) > (ulong)total)
		{
			throw new InvalidDataException($"structure at 0x{offset:X} exceeds file size");
		}
		return (int)offset;
	}

	private static string ReadCString(byte[] raw, ulong start, ulong limit)
	{
		limit = Math.Min(limit, (ulong)raw.Length);
		if (start >= limit)
		{
			return "";
		}
		int num = (int)start;
		int i = num;
		for (int num2 = (int)limit; i < num2 && raw[i] != 0; i++)
		{
		}
		return Encoding.UTF8.GetString(raw, num, i - num);
	}

	private static ushort U16(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o));
	}

	private static uint U32(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o));
	}

	private static ulong U64(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(o));
	}

	private static string SegmentTypeName(uint t)
	{
		return t switch
		{
			0u => "NULL", 
			1u => "LOAD", 
			2u => "DYNAMIC", 
			3u => "INTERP", 
			4u => "NOTE", 
			5u => "SHLIB", 
			6u => "PHDR", 
			7u => "TLS", 
			1685382480u => "GNU_EH_FRAME", 
			1685382481u => "GNU_STACK", 
			1685382482u => "GNU_RELRO", 
			1879048193u => "ARM_EXIDX", 
			_ => $"0x{t:X}", 
		};
	}

	private static string SegmentFlags(uint f)
	{
		return $"{(((f & 4) != 0) ? 82 : 45)}{(((f & 2) != 0) ? 87 : 45)}{(((f & 1) != 0) ? 88 : 45)}";
	}

	private static string SectionTypeName(uint t)
	{
		return t switch
		{
			0u => "NULL", 
			1u => "PROGBITS", 
			2u => "SYMTAB", 
			3u => "STRTAB", 
			4u => "RELA", 
			5u => "HASH", 
			6u => "DYNAMIC", 
			7u => "NOTE", 
			8u => "NOBITS", 
			9u => "REL", 
			11u => "DYNSYM", 
			14u => "INIT_ARRAY", 
			15u => "FINI_ARRAY", 
			1879048182u => "GNU_HASH", 
			1879048190u => "VERNEED", 
			1879048191u => "VERSYM", 
			_ => $"0x{t:X}", 
		};
	}

	private static string SectionFlags(ulong f)
	{
		StringBuilder stringBuilder = new StringBuilder();
		if ((f & 2) != 0L)
		{
			stringBuilder.Append('A');
		}
		if ((f & 1) != 0L)
		{
			stringBuilder.Append('W');
		}
		if ((f & 4) != 0L)
		{
			stringBuilder.Append('X');
		}
		return stringBuilder.ToString();
	}
}
