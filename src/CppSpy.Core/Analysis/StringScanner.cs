using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CppSpy.Core.Analysis;

public static class StringScanner
{
	public const int DefaultMinLength = 4;

	public static List<DetectedString> Scan(BinaryImage image, int minLength = 4)
	{
		List<DetectedString> list = new List<DetectedString>();
		foreach (var (start, end) in DataRanges(image))
		{
			ScanUtf8(image, start, end, minLength, list);
			ScanUtf16(image, start, end, minLength, list);
		}
		list.Sort((DetectedString a, DetectedString b) => a.Offset.CompareTo(b.Offset));
		return list;
	}

	private static IEnumerable<(int Start, int End)> DataRanges(BinaryImage image)
	{
		List<(ulong, ulong)> list = (from s in image.Sections
			where s.IsAlloc && !s.IsExec && s.HasFileData && s.Size != 0
			select (Offset: s.Offset, Size: s.Size)).ToList();
		if (list.Count == 0)
		{
			list = (from s in image.Segments
				where s.Type == "LOAD" && s.FileSize != 0
				select (Offset: s.Offset, FileSize: s.FileSize)).ToList();
		}
		foreach (var (num, num2) in list)
		{
			if (num < (ulong)image.Raw.Length)
			{
				ulong num3 = Math.Min(num + num2, (ulong)image.Raw.Length);
				yield return (Start: (int)num, End: (int)num3);
			}
		}
	}

	private static void ScanUtf8(BinaryImage image, int start, int end, int minLength, List<DetectedString> output)
	{
		byte[] raw = image.Raw;
		int num = start;
		while (num < end)
		{
			int num2 = num;
			int num3 = 0;
			while (num < end)
			{
				int num4 = Utf8CharLength(raw, num, end);
				if (num4 == 0)
				{
					break;
				}
				num += num4;
				num3++;
			}
			if (num3 >= minLength)
			{
				output.Add(Make(image, num2, Encoding.UTF8.GetString(raw, num2, num - num2), StringEncoding.Utf8));
			}
			if (num == num2)
			{
				num++;
			}
			else if (num < end)
			{
				num++;
			}
		}
	}

	private static void ScanUtf16(BinaryImage image, int start, int end, int minLength, List<DetectedString> output)
	{
		byte[] raw = image.Raw;
		int num = (start + 1) & -2;
		while (num + 1 < end)
		{
			int num2 = num;
			int num3 = 0;
			StringBuilder stringBuilder = new StringBuilder();
			while (num + 1 < end && raw[num + 1] == 0 && IsPrintableAscii(raw[num]))
			{
				stringBuilder.Append((char)raw[num]);
				num += 2;
				num3++;
			}
			if (num3 >= minLength)
			{
				output.Add(Make(image, num2, stringBuilder.ToString(), StringEncoding.Utf16Le));
			}
			if (num == num2)
			{
				num += 2;
			}
		}
	}

	private static DetectedString Make(BinaryImage image, int offset, string text, StringEncoding enc)
	{
		return new DetectedString((ulong)(((long?)image.OffsetToVaddr((ulong)offset)) ?? ((long)offset)), (ulong)offset, text, enc);
	}

	private static bool IsPrintableAscii(byte b)
	{
		if (b < 32 || b > 126)
		{
			return b == 9;
		}
		return true;
	}

	private static int Utf8CharLength(byte[] b, int i, int end)
	{
		byte b2 = b[i];
		if (IsPrintableAscii(b2))
		{
			return 1;
		}
		int num;
		switch (b2)
		{
		default:
			return 0;
		case 240:
		case 241:
		case 242:
		case 243:
		case 244:
			num = 4;
			break;
		case 224:
		case 225:
		case 226:
		case 227:
		case 228:
		case 229:
		case 230:
		case 231:
		case 232:
		case 233:
		case 234:
		case 235:
		case 236:
		case 237:
		case 238:
		case 239:
			num = 3;
			break;
		case 194:
		case 195:
		case 196:
		case 197:
		case 198:
		case 199:
		case 200:
		case 201:
		case 202:
		case 203:
		case 204:
		case 205:
		case 206:
		case 207:
		case 208:
		case 209:
		case 210:
		case 211:
		case 212:
		case 213:
		case 214:
		case 215:
		case 216:
		case 217:
		case 218:
		case 219:
		case 220:
		case 221:
		case 222:
		case 223:
			num = 2;
			break;
		}
		int num2 = num;
		if (i + num2 > end)
		{
			return 0;
		}
		for (int j = 1; j < num2; j++)
		{
			if ((b[i + j] & 0xC0) != 128)
			{
				return 0;
			}
		}
		if (num2 == 3 && ((b2 == 224 && b[i + 1] < 160) || (b2 == 237 && b[i + 1] >= 160)))
		{
			return 0;
		}
		if (num2 == 4 && ((b2 == 240 && b[i + 1] < 144) || (b2 == 244 && b[i + 1] >= 144)))
		{
			return 0;
		}
		if (num2 == 2 && b2 == 194 && b[i + 1] < 160)
		{
			return 0;
		}
		return num2;
	}
}
