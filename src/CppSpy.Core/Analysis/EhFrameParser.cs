using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CppSpy.Core.Analysis;

public static class EhFrameParser
{
	private const int MaxRecords = 4000000;

	public static List<(ulong Start, ulong Size)> Parse(BinaryImage image)
	{
		List<(ulong, ulong)> list = new List<(ulong, ulong)>();
		Section section = image.Sections.FirstOrDefault((Section s) => s.Name == ".eh_frame" && s.HasFileData && s.Size >= 8);
		if ((object)section == null || section.Offset >= (ulong)image.Raw.Length)
		{
			return list;
		}
		ulong num = Math.Min(section.Offset + section.Size, (ulong)image.Raw.Length);
		byte[] raw = image.Raw;
		Dictionary<ulong, byte> dictionary = new Dictionary<ulong, byte>();
		ulong num2 = section.Offset;
		try
		{
			int num3 = 0;
			while (num2 + 4 <= num && num3 < 4000000)
			{
				ulong key = num2;
				ulong num4 = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan((int)num2));
				num2 += 4;
				switch (num4)
				{
				case 4294967295uL:
					if (num2 + 8 <= num)
					{
						num4 = BinaryPrimitives.ReadUInt64LittleEndian(raw.AsSpan((int)num2));
						num2 += 8;
						break;
					}
					goto end_IL_0198;
				case 0uL:
					goto end_IL_0198;
				}
				ulong num5 = num2;
				ulong num6 = num2 + num4;
				if (num6 > num || num6 < num2)
				{
					break;
				}
				uint num7 = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan((int)num2));
				if (num7 == 0)
				{
					dictionary[key] = ParseCie(raw, num5 + 4, num6);
				}
				else
				{
					ulong num8 = num5 - num7;
					if (!dictionary.TryGetValue(num8, out var value))
					{
						value = (dictionary[num8] = ParseCieAt(raw, num8, num));
					}
					ulong pos = num5 + 4;
					if (ReadEncoded(raw, ref pos, value, section, image, out var value2) && ReadEncoded(raw, ref pos, (byte)(value & 0xF), section, image, out var value3) && value3 != 0)
					{
						list.Add((value2, value3));
					}
				}
				num2 = num6;
				num3++;
				continue;
				end_IL_0198:
				break;
			}
		}
		catch (ArgumentOutOfRangeException)
		{
		}
		return list;
	}

	private static byte ParseCieAt(byte[] raw, ulong offset, ulong end)
	{
		if (offset + 8 > end)
		{
			return 27;
		}
		ulong num = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan((int)offset));
		ulong num2 = offset + 4;
		if (num != 0L && num != uint.MaxValue)
		{
			return ParseCie(raw, num2 + 4, Math.Min(num2 + num, end));
		}
		return 27;
	}

	private static byte ParseCie(byte[] raw, ulong pos, ulong end)
	{
		if (pos >= end)
		{
			return 0;
		}
		byte b = raw[pos++];
		int num = (int)pos;
		while (pos < end && raw[pos] != 0)
		{
			pos++;
		}
		string text = Encoding.ASCII.GetString(raw, num, (int)pos - num);
		pos++;
		if (text.StartsWith("eh", StringComparison.Ordinal))
		{
			pos += 8;
		}
		Uleb(raw, ref pos);
		Sleb(raw, ref pos);
		if (b == 1)
		{
			pos++;
		}
		else
		{
			Uleb(raw, ref pos);
		}
		if (!text.StartsWith('z'))
		{
			return 0;
		}
		ulong num2 = Uleb(raw, ref pos);
		ulong num3 = pos + num2;
		byte result = 0;
		ReadOnlySpan<char> readOnlySpan = text.AsSpan(1);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			char c = readOnlySpan[i];
			if (pos >= num3)
			{
				break;
			}
			switch (c)
			{
			case 'R':
				result = raw[pos++];
				break;
			case 'L':
				pos++;
				break;
			case 'P':
			{
				byte enc = raw[pos++];
				pos += (ulong)EncodedSize(enc);
				break;
			}
			}
		}
		return result;
	}

	private static int EncodedSize(byte enc)
	{
		switch (enc & 0xF)
		{
		case 0:
		case 4:
		case 12:
			return 8;
		case 2:
		case 10:
			return 2;
		case 3:
		case 11:
			return 4;
		default:
			return 4;
		}
	}

	private static bool ReadEncoded(byte[] raw, ref ulong pos, byte enc, Section sec, BinaryImage image, out ulong value)
	{
		value = 0uL;
		if (enc == byte.MaxValue)
		{
			return false;
		}
		ulong num = pos;
		long num2;
		switch (enc & 0xF)
		{
		case 0:
		case 4:
			num2 = (long)BinaryPrimitives.ReadUInt64LittleEndian(raw.AsSpan((int)pos));
			pos += 8uL;
			break;
		case 12:
			num2 = BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan((int)pos));
			pos += 8uL;
			break;
		case 2:
			num2 = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan((int)pos));
			pos += 2uL;
			break;
		case 10:
			num2 = BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan((int)pos));
			pos += 2uL;
			break;
		case 3:
			num2 = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan((int)pos));
			pos += 4uL;
			break;
		case 11:
			num2 = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan((int)pos));
			pos += 4uL;
			break;
		case 1:
			num2 = (long)Uleb(raw, ref pos);
			break;
		case 9:
			num2 = Sleb(raw, ref pos);
			break;
		default:
			return false;
		}
		if ((enc & 0x70) == 16)
		{
			ulong num3 = sec.Addr + (num - sec.Offset);
			num2 += (long)num3;
		}
		value = (ulong)num2;
		return true;
	}

	private static ulong Uleb(byte[] raw, ref ulong pos)
	{
		ulong num = 0uL;
		int num2 = 0;
		do
		{
			byte b = raw[pos++];
			if (num2 < 64)
			{
				num |= (ulong)((long)(b & 0x7F) << num2);
			}
			num2 += 7;
			if ((b & 0x80) == 0)
			{
				return num;
			}
		}
		while (num2 <= 70);
		throw new ArgumentOutOfRangeException("raw", "overlong LEB128");
	}

	private static long Sleb(byte[] raw, ref ulong pos)
	{
		long num = 0L;
		int num2 = 0;
		byte b;
		do
		{
			b = raw[pos++];
			if (num2 < 64)
			{
				num |= (long)(b & 0x7F) << num2;
			}
			num2 += 7;
			if (num2 > 70)
			{
				throw new ArgumentOutOfRangeException("raw", "overlong LEB128");
			}
		}
		while ((b & 0x80) != 0);
		if (num2 < 64 && (b & 0x40) != 0)
		{
			num |= -1L << num2;
		}
		return num;
	}
}
