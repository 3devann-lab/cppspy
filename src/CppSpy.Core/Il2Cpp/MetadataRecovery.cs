using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Il2Cpp;

public static class MetadataRecovery
{
	public readonly record struct AffineXor(int Mul, int Add)
	{
		public bool IsIdentity
		{
			get
			{
				if (Mul == 0)
				{
					return Add == 0;
				}
				return false;
			}
		}

		public byte Key(long position)
		{
			return (byte)((Mul * position + Add) & 0xFF);
		}

		public override string ToString()
		{
			if (!IsIdentity)
			{
				return $"byte ^ ({Mul} * offset + {Add})";
			}
			return "none";
		}

		public void Apply(byte[] data, int start, int length)
		{
			for (int i = start; i < start + length; i++)
			{
				data[i] ^= Key(i);
			}
		}
	}

	private sealed record Kind(string Name, int Rec, int TokenOffset, uint Top, int MinRun);

	private sealed record Run(int Offset, int Count, int Rec);

	private sealed record Found(int Offset, int Count, int Rec)
	{
		public int Size => Count * Rec;

		public int End => Offset + Size;
	}

	private readonly record struct TypeRec(int GenericContainer, int FieldStart, int MethodStart, int NestedStart, int InterfacesStart, int VtableStart, int InterfaceOffsetsStart, int MethodCount, int PropertyCount, int FieldCount, int EventCount, int NestedCount, int VtableCount, int InterfacesCount, int InterfaceOffsetsCount)
	{
		public static TypeRec Read(byte[] d, int o)
		{
			return new TypeRec(I(24), I(32), I(36), I(48), I(52), I(56), I(60), U(64), U(66), U(68), U(70), U(72), U(74), U(76), U(78));
			int I(int off)
			{
				return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o + off));
			}
			int U(int off)
			{
				return BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + off));
			}
		}
	}

	private const uint Sanity = 4205910959u;

	private static readonly Kind[] Kinds = new Kind[7]
	{
		new Kind("typeDefinitions", 88, 84, 2u, 12),
		new Kind("methods32", 32, 20, 6u, 24),
		new Kind("methods36", 36, 24, 6u, 24),
		new Kind("fields", 12, 8, 4u, 24),
		new Kind("parameters", 12, 4, 8u, 24),
		new Kind("properties", 20, 16, 23u, 12),
		new Kind("events", 24, 20, 20u, 6)
	};

	private static readonly string[] TableNames = new string[31]
	{
		"stringLiteral", "stringLiteralData", "string", "events", "properties", "methods", "parameterDefaultValues", "fieldDefaultValues", "fieldAndParameterDefaultValueData", "fieldMarshaledSizes",
		"parameters", "fields", "genericParameters", "genericParameterConstraints", "genericContainers", "nestedTypes", "interfaces", "vtableMethods", "interfaceOffsets", "typeDefinitions",
		"images", "assemblies", "fieldRefs", "referencedAssemblies", "attributeData", "attributeDataRange", "unresolvedVirtualCallParameterTypes", "unresolvedVirtualCallParameterRanges", "windowsRuntimeTypeNames", "windowsRuntimeStrings",
		"exportedTypeDefinitions"
	};

	private const int T_StringLiteral = 0;

	private const int T_StringLiteralData = 1;

	private const int T_String = 2;

	private const int T_Events = 3;

	private const int T_Properties = 4;

	private const int T_Methods = 5;

	private const int T_ParamDefaults = 6;

	private const int T_FieldDefaults = 7;

	private const int T_DefaultData = 8;

	private const int T_Marshaled = 9;

	private const int T_Parameters = 10;

	private const int T_Fields = 11;

	private const int T_GenericParams = 12;

	private const int T_Constraints = 13;

	private const int T_GenericContainers = 14;

	private const int T_Nested = 15;

	private const int T_Interfaces = 16;

	private const int T_Vtable = 17;

	private const int T_InterfaceOffsets = 18;

	private const int T_TypeDefs = 19;

	private const int T_Images = 20;

	private const int T_Assemblies = 21;

	private const int T_FieldRefs = 22;

	private const int T_RefAssemblies = 23;

	private const int T_AttributeData = 24;

	private const int T_AttributeRanges = 25;

	public static bool LooksStandard(byte[] d)
	{
		if (d.Length < 264 || BinaryPrimitives.ReadUInt32LittleEndian(d) != 4205910959u)
		{
			return false;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4));
		if ((num < 24 || num > 39) ? true : false)
		{
			return false;
		}
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8));
		int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(12));
		if (num2 >= 0 && num3 >= 0)
		{
			return (long)num2 + (long)num3 <= d.Length;
		}
		return false;
	}

	private static double TextScore(ReadOnlySpan<byte> s)
	{
		int num = 0;
		for (int i = 0; i < s.Length; i++)
		{
			byte b = s[i];
			bool flag = b == 0;
			if (!flag)
			{
				bool flag2 = (((uint)(b - 9) <= 1u || b == 13) ? true : false);
				flag = flag2;
			}
			if (flag || (b >= 32 && b < 127))
			{
				num++;
			}
			else
			{
				if (b < 194 || b > 244)
				{
					continue;
				}
				int num2 = ((b >= 240) ? 3 : ((b < 224) ? 1 : 2));
				if (i + num2 >= s.Length)
				{
					continue;
				}
				bool flag3 = true;
				for (int j = 1; j <= num2; j++)
				{
					if ((s[i + j] & 0xC0) != 128)
					{
						flag3 = false;
						break;
					}
				}
				if (flag3)
				{
					num += num2 + 1;
					i += num2;
				}
			}
		}
		if (s.Length != 0)
		{
			return (double)num / (double)s.Length;
		}
		return 0.0;
	}

	public static AffineXor? DetectCipher(byte[] d, int start, int end, out double score)
	{
		score = 0.0;
		int num = end - start;
		if (num < 256)
		{
			return null;
		}
		List<int> windows = new List<int>();
		for (int i = 0; i < 8; i++)
		{
			windows.Add(start + (int)((long)(num - 160) * (long)(2 * i + 1) / 16));
		}
		AffineXor affineXor = new AffineXor(0, 0);
		double num2 = Score(affineXor);
		if (num2 < 0.97)
		{
			for (int j = 0; j < 256; j++)
			{
				for (int k = 0; k < 256; k++)
				{
					AffineXor affineXor2 = new AffineXor(j, k);
					int num3 = windows[0];
					int num4 = 0;
					for (int l = 0; l < 24; l++)
					{
						switch ((byte)(d[num3 + l] ^ affineXor2.Key(num3 + l)))
						{
						case 0:
						case 32:
						case 33:
						case 34:
						case 35:
						case 36:
						case 37:
						case 38:
						case 39:
						case 40:
						case 41:
						case 42:
						case 43:
						case 44:
						case 45:
						case 46:
						case 47:
						case 48:
						case 49:
						case 50:
						case 51:
						case 52:
						case 53:
						case 54:
						case 55:
						case 56:
						case 57:
						case 58:
						case 59:
						case 60:
						case 61:
						case 62:
						case 63:
						case 64:
						case 65:
						case 66:
						case 67:
						case 68:
						case 69:
						case 70:
						case 71:
						case 72:
						case 73:
						case 74:
						case 75:
						case 76:
						case 77:
						case 78:
						case 79:
						case 80:
						case 81:
						case 82:
						case 83:
						case 84:
						case 85:
						case 86:
						case 87:
						case 88:
						case 89:
						case 90:
						case 91:
						case 92:
						case 93:
						case 94:
						case 95:
						case 96:
						case 97:
						case 98:
						case 99:
						case 100:
						case 101:
						case 102:
						case 103:
						case 104:
						case 105:
						case 106:
						case 107:
						case 108:
						case 109:
						case 110:
						case 111:
						case 112:
						case 113:
						case 114:
						case 115:
						case 116:
						case 117:
						case 118:
						case 119:
						case 120:
						case 121:
						case 122:
						case 123:
						case 124:
						case 125:
						case 126:
							num4++;
							break;
						}
					}
					if (num4 >= 20)
					{
						double num5 = Score(affineXor2);
						if (num5 > num2)
						{
							num2 = num5;
							affineXor = affineXor2;
						}
					}
				}
			}
		}
		score = num2;
		if (!(num2 >= 0.9))
		{
			return null;
		}
		return affineXor;
		double Score(AffineXor c)
		{
			double num6 = 0.0;
			byte[] array = new byte[160];
			foreach (int item in windows)
			{
				for (int m = 0; m < array.Length; m++)
				{
					array[m] = (byte)(d[item + m] ^ c.Key(item + m));
				}
				num6 += TextScore(array);
			}
			return num6 / (double)windows.Count;
		}
	}

	private static Found? FindTable(uint[] w, Kind kind)
	{
		int num = kind.Rec / 4;
		int num2 = kind.TokenOffset / 4;
		List<Run> list = new List<Run>();
		int num3 = 0;
		while (num3 + num2 < w.Length)
		{
			uint num4 = w[num3 + num2];
			if (num4 >> 24 == kind.Top && (num4 & 0xFFFFFF) < 3145728)
			{
				int num5 = 1;
				int num6 = num3;
				while (true)
				{
					int num7 = num6 + num;
					if (num7 + num2 >= w.Length)
					{
						break;
					}
					uint num8 = w[num7 + num2];
					if (num8 >> 24 != kind.Top || (num8 & 0xFFFFFF) >= 3145728)
					{
						break;
					}
					num5++;
					num6 = num7;
				}
				if (num5 >= kind.MinRun)
				{
					list.Add(new Run(num3 * 4, num5, kind.Rec));
					num3 = num6 + num;
					continue;
				}
			}
			num3++;
		}
		Found found = null;
		int num9 = 0;
		while (num9 < list.Count)
		{
			Run run = list[num9];
			int offset = run.Offset;
			int num10 = run.Count;
			int i;
			for (i = num9 + 1; i < list.Count && list[i].Offset == offset + num10 * kind.Rec; i++)
			{
				num10 += list[i].Count;
			}
			if ((object)found == null || num10 > found.Count)
			{
				found = new Found(offset, num10, kind.Rec);
			}
			num9 = i;
		}
		return found;
	}

	public static Result<(byte[] Data, MetadataRecoveryReport Report)> Recover(byte[] original, IProgress<string>? progress = null)
	{
		MetadataRecoveryReport metadataRecoveryReport = new MetadataRecoveryReport();
		if (original.Length < 4096)
		{
			return Result<(byte[], MetadataRecoveryReport)>.Fail("The file is too small to be a global-metadata.dat.");
		}
		byte[] array = (byte[])original.Clone();
		int num = array.Length / 4;
		uint[] array2 = new uint[num];
		Buffer.BlockCopy(array, 0, array2, 0, num * 4);
		progress?.Report("Looking for the string literal table...");
		int num2 = -1;
		int num3 = 0;
		long num4 = 0L;
		for (int i = 0; i < Math.Min(array.Length - 64, 131072); i += 4)
		{
			int j = 0;
			uint num5 = 0u;
			for (; i + 8 * (j + 1) <= array.Length; j++)
			{
				uint num6 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(i + 8 * j));
				if (BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(i + 8 * j + 4)) != num5 || num6 > 8000000)
				{
					break;
				}
				num5 += num6;
			}
			if (j > num3)
			{
				num3 = j;
				num2 = i;
				num4 = num5;
			}
		}
		if (num3 < 16)
		{
			return Result<(byte[], MetadataRecoveryReport)>.Fail("Could not find the string literal table; this metadata is damaged in a way the recovery does not know.");
		}
		int num7 = num2 + num3 * 8;
		int num8 = (int)(num7 + num4);
		metadataRecoveryReport.Add($"string literal table at 0x{num2:X} ({num3:N0} literals, {num4:N0} bytes of text)");
		progress?.Report("Locating the numeric tables...");
		Found found = FindTable(array2, Kinds[0]);
		Found found2 = FindTable(array2, Kinds[1]);
		Found found3 = FindTable(array2, Kinds[2]);
		Found found4 = (((found3?.Count ?? 0) >= (found2?.Count ?? 0)) ? found3 : found2);
		bool flag = (object)found4 != null && found4.Rec == 36;
		Found found5 = FindTable(array2, Kinds[3]);
		Found found6 = FindTable(array2, Kinds[4]);
		Found found7 = FindTable(array2, Kinds[5]);
		Found found8 = FindTable(array2, Kinds[6]);
		if ((object)found == null || (object)found4 == null || (object)found5 == null || (object)found6 == null)
		{
			return Result<(byte[], MetadataRecoveryReport)>.Fail("Could not locate the type, method, field and parameter tables in this metadata.");
		}
		metadataRecoveryReport.Add($"{found.Count:N0} types, {found4.Count:N0} methods, {found5.Count:N0} fields, {found6.Count:N0} parameters located by their tokens");
		(int, int)[] array3 = new(int, int)[TableNames.Length];
		for (int k = 0; k < array3.Length; k++)
		{
			array3[k] = (0, 0);
		}
		array3[0] = (num2, num3 * 8);
		array3[1] = (num7, (int)num4);
		int value = new int?[3]
		{
			found8?.Offset,
			found7?.Offset,
			found4.Offset
		}.Where((int? o) => o.HasValue).Min().Value;
		array3[3] = (((object)found8 == null) ? (value, 0) : (found8.Offset, found8.Size));
		array3[4] = (((object)found7 == null) ? (found4.Offset, 0) : (found7.Offset, found7.Size));
		array3[5] = (found4.Offset, found4.Size);
		array3[10] = (found6.Offset, found6.Size);
		array3[11] = (found5.Offset, found5.Size);
		array3[19] = (found.Offset, found.Size);
		TypeRec[] typeRecords = new TypeRec[found.Count];
		for (int num9 = 0; num9 < typeRecords.Length; num9++)
		{
			typeRecords[num9] = TypeRec.Read(array, found.Offset + num9 * 88);
		}
		int end = found4.End;
		DeriveDefaultValueTables(array, array2, array3, end, found6.Offset, found5.Count, found6.Count, metadataRecoveryReport);
		int end2 = found5.End;
		int offset = found.Offset;
		int num10 = Max((TypeRec t) => (long)t.NestedStart + (long)t.NestedCount) * 4;
		int num11 = Max((TypeRec t) => (long)t.InterfacesStart + (long)t.InterfacesCount) * 4;
		int num12 = Max((TypeRec t) => (long)t.VtableStart + (long)t.VtableCount) * 4;
		int num13 = Max((TypeRec t) => (long)t.InterfaceOffsetsStart + (long)t.InterfaceOffsetsCount) * 8;
		int num14 = Max((TypeRec t) => (long)t.GenericContainer + 1L);
		for (int num15 = 0; num15 < found4.Count; num15++)
		{
			int num16 = BinaryPrimitives.ReadInt32LittleEndian(array.AsSpan(found4.Offset + num15 * found4.Rec + (flag ? 20 : 16)));
			if (num16 >= num14)
			{
				num14 = num16 + 1;
			}
		}
		int num17 = 0;
		int num18 = 0;
		int num19 = offset - end2;
		int num20 = num10 + num11 + num12 + num13;
		int num21 = num19 - num20;
		int num22 = num14 * 16;
		int num23 = num21 - num22;
		if (num21 >= 0 && num23 >= 0)
		{
			int at = end2 + num23;
			num17 = ContainersParameterCount(array, at, num14);
			if (num17 >= 0 && num17 * 16 <= num23)
			{
				num18 = (num23 - num17 * 16) / 4;
				int num24 = end2;
				array3[12] = (num24, num17 * 16);
				num24 += num17 * 16;
				array3[13] = (num24, num18 * 4);
				num24 += num18 * 4;
				array3[14] = (num24, num22);
				num24 += num22;
				array3[15] = (num24, num10);
				num24 += num10;
				array3[16] = (num24, num11);
				num24 += num11;
				array3[17] = (num24, num12);
				num24 += num12;
				array3[18] = (num24, num13);
				num24 += num13;
				metadataRecoveryReport.Add($"generic, nested, interface and vtable tables placed exactly ({num17:N0} generic parameters)");
			}
			else
			{
				metadataRecoveryReport.Add("the generic parameter tables could not be told apart; generic type information is incomplete");
			}
		}
		else
		{
			metadataRecoveryReport.Add("the tables between fields and types do not add up; interface and generic information is incomplete");
		}
		DeriveImages(array, array3, found.End, typeRecords.Length, metadataRecoveryReport);
		progress?.Report("Decrypting strings...");
		int num25 = value;
		double score;
		AffineXor? affineXor = DetectCipher(array, num7, num8, out score);
		if (affineXor.HasValue)
		{
			AffineXor valueOrDefault = affineXor.GetValueOrDefault();
			valueOrDefault.Apply(array, num7, num8 - num7);
			if (!valueOrDefault.IsIdentity)
			{
				metadataRecoveryReport.Add($"string literals decrypted ({valueOrDefault}, text score {score:P0})");
			}
		}
		else
		{
			metadataRecoveryReport.Add("the string literals use an unknown cipher and stay unreadable");
		}
		double score2;
		AffineXor? affineXor2 = DetectCipher(array, num8, num25, out score2);
		int num26 = num8;
		if (affineXor2.HasValue)
		{
			AffineXor valueOrDefault2 = affineXor2.GetValueOrDefault();
			valueOrDefault2.Apply(array, num8, num25 - num8);
			if (!valueOrDefault2.IsIdentity)
			{
				metadataRecoveryReport.Add($"identifier names decrypted ({valueOrDefault2}, text score {score2:P0})");
			}
			num26 = CalibrateHeapStart(array, num8, num25, array3, metadataRecoveryReport);
		}
		else
		{
			metadataRecoveryReport.Add("the identifier heap uses an unknown cipher; types and members get generated names");
		}
		array3[2] = (num26, num25 - num26);
		FillRemaining(array, array3);
		byte[] array4 = new byte[8 + 8 * TableNames.Length];
		BinaryPrimitives.WriteUInt32LittleEndian(array4, 4205910959u);
		BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(4), flag ? 31 : 29);
		for (int num27 = 0; num27 < TableNames.Length; num27++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(8 + 8 * num27), array3[num27].Item1);
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(12 + 8 * num27), array3[num27].Item2);
		}
		Array.Clear(array, 0, num2);
		Array.Copy(array4, array, array4.Length);
		metadataRecoveryReport.Add($"header rebuilt for metadata version {(flag ? 31 : 29)}");
		metadataRecoveryReport.Recovered = true;
		return Result<(byte[], MetadataRecoveryReport)>.Ok((array, metadataRecoveryReport));
		int Max(Func<TypeRec, long> f)
		{
			return (int)Math.Min(typeRecords.Select(f).DefaultIfEmpty(0L).Max(), 134217727L);
		}
	}

	private static int ContainersParameterCount(byte[] d, int at, int containers)
	{
		int num = 0;
		for (int i = 0; i < containers; i++)
		{
			int num2 = at + i * 16;
			if (num2 + 16 > d.Length)
			{
				return -1;
			}
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 4));
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 12));
			int num5 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 8));
			bool flag = num3 < 0 || num3 > 64 || num4 < 0;
			if (!flag)
			{
				bool flag2 = ((num5 < 0 || num5 > 1) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				return -1;
			}
			num = Math.Max(num, num4 + num3);
		}
		return num;
	}

	private static void DeriveDefaultValueTables(byte[] d, uint[] w, (int Off, int Size)[] tab, int start, int end, int fieldCount, int paramCount, MetadataRecoveryReport report)
	{
		if (end <= start)
		{
			tab[6] = (Off: start, Size: 0);
			tab[7] = (Off: start, Size: 0);
			tab[8] = (Off: start, Size: 0);
			tab[9] = (Off: end, Size: 0);
			return;
		}
		int num = Chain(start, paramCount);
		int num2 = start + num * 12;
		int num3 = Chain(num2, fieldCount);
		int num4 = num2 + num3 * 12;
		int i = 0;
		long num5 = long.MaxValue;
		for (; end - (i + 1) * 12 >= num4; i++)
		{
			int num6 = end - (i + 1) * 12;
			int num7 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num6));
			int num8 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num6 + 4));
			int num9 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num6 + 8));
			if (num7 >= num5 || num7 < 0 || num7 >= fieldCount || num8 < 0 || num8 > 1000000 || num9 < 0 || num9 > 1048576)
			{
				break;
			}
			num5 = num7;
		}
		int num10 = end - i * 12;
		tab[6] = (Off: start, Size: num * 12);
		tab[7] = (Off: num2, Size: num3 * 12);
		tab[8] = (Off: num4, Size: Math.Max(0, num10 - num4));
		tab[9] = (Off: num10, Size: i * 12);
		report.Add($"{num:N0} parameter and {num3:N0} field default values located");
		int Chain(int from, int limitIndex)
		{
			int j = 0;
			long num11 = -1L;
			long num12 = -1L;
			for (; from + (j + 1) * 12 <= end; j++)
			{
				int num13 = from + j * 12;
				int num14 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num13));
				int num15 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num13 + 4));
				int num16 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num13 + 8));
				if (num14 <= num11 || num14 >= limitIndex || num15 < 0 || num15 > 1000000 || num16 < -1 || (num16 >= 0 && num16 < num12))
				{
					break;
				}
				num11 = num14;
				if (num16 >= 0)
				{
					num12 = num16;
				}
			}
			return j;
		}
	}

	private static void DeriveImages(byte[] d, (int Off, int Size)[] tab, int start, int typeCount, MetadataRecoveryReport report)
	{
		int num = 0;
		long num2 = 0L;
		while (start + (num + 1) * 40 <= d.Length)
		{
			int num3 = start + num * 40;
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num3 + 8));
			int num5 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num3 + 12));
			if (num4 != num2 || num5 < 0 || num5 > typeCount)
			{
				break;
			}
			num2 += num5;
			num++;
			if (num2 == typeCount)
			{
				break;
			}
		}
		if (num > 0 && num2 == typeCount)
		{
			tab[20] = (Off: start, Size: num * 40);
			tab[21] = (Off: start + num * 40, Size: num * 64);
			int item = start + num * 104;
			tab[22] = (Off: item, Size: 0);
			report.Add($"{num} assemblies located");
		}
		else
		{
			report.Add("the assembly table could not be located; types are grouped without assembly names");
		}
	}

	private static int CalibrateHeapStart(byte[] d, int guess, int heapEnd, (int Off, int Size)[] tab, MetadataRecoveryReport report)
	{
		(int Off, int Size) tuple = tab[19];
		int item = tuple.Off;
		int num = Math.Min(tuple.Size / 88, 400);
		if (num < 8)
		{
			return guess;
		}
		int num2 = 0;
		int num3 = -1;
		for (int i = -16; i <= 64; i++)
		{
			int num4 = 0;
			for (int j = 0; j < num; j++)
			{
				int num5 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(item + j * 88));
				int num6 = guess + i + num5;
				if (num5 < 0 || num6 <= 0 || num6 + 2 >= heapEnd)
				{
					continue;
				}
				bool flag = num6 == guess + i || d[num6 - 1] == 0;
				int num7 = num6;
				while (true)
				{
					bool flag2 = num7 < heapEnd && d[num7] != 0 && num7 - num6 < 200;
					if (flag2)
					{
						bool flag3 = char.IsLetterOrDigit((char)d[num7]);
						if (!flag3)
						{
							bool flag4;
							switch (d[num7])
							{
							case 36:
							case 46:
							case 60:
							case 62:
							case 95:
							case 96:
							case 124:
								flag4 = true;
								break;
							default:
								flag4 = false;
								break;
							}
							flag3 = flag4;
						}
						flag2 = flag3;
					}
					if (!flag2)
					{
						break;
					}
					num7++;
				}
				if (flag && num7 > num6 && num7 < heapEnd && d[num7] == 0)
				{
					num4++;
				}
			}
			if (num4 > num3)
			{
				num3 = num4;
				num2 = i;
			}
		}
		if (num2 != 0)
		{
			report.Add($"identifier heap start corrected by {num2} bytes");
		}
		return guess + num2;
	}

	private static void FillRemaining(byte[] d, (int Off, int Size)[] tab)
	{
		int val = (from t in tab
			where t.Size > 0
			select t.Off + t.Size).DefaultIfEmpty(0).Max();
		for (int num = 0; num < tab.Length; num++)
		{
			if (tab[num].Size == 0 && (tab[num].Off <= 0 || tab[num].Off > d.Length))
			{
				tab[num] = (Off: Math.Min(val, d.Length), Size: 0);
			}
		}
	}
}
