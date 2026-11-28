using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public sealed class Constants
{
	private readonly Il2CppProgram _p;

	private Dictionary<int, FieldDefault>? _fieldDefaults;

	private Dictionary<int, ParamDefault>? _paramDefaults;

	private Dictionary<(int Type, long Value), string>? _enumNames;

	public Constants(Il2CppProgram program)
	{
		_p = program;
	}

	public bool TryFieldDefault(int fieldIndex, out FieldDefault def)
	{
		Dictionary<int, FieldDefault> dictionary = _fieldDefaults;
		if (dictionary == null)
		{
			dictionary = new Dictionary<int, FieldDefault>();
			FieldDefault[] fieldDefaults = _p.Meta.FieldDefaults;
			for (int i = 0; i < fieldDefaults.Length; i++)
			{
				FieldDefault value = fieldDefaults[i];
				dictionary[value.FieldIndex] = value;
			}
			_fieldDefaults = dictionary;
		}
		return dictionary.TryGetValue(fieldIndex, out def);
	}

	public bool TryParamDefault(int paramIndex, out ParamDefault def)
	{
		Dictionary<int, ParamDefault> dictionary = _paramDefaults;
		if (dictionary == null)
		{
			dictionary = new Dictionary<int, ParamDefault>();
			ParamDefault[] paramDefaults = _p.Meta.ParamDefaults;
			for (int i = 0; i < paramDefaults.Length; i++)
			{
				ParamDefault value = paramDefaults[i];
				dictionary[value.ParameterIndex] = value;
			}
			_paramDefaults = dictionary;
		}
		return dictionary.TryGetValue(paramIndex, out def);
	}

	public object? Read(TypeRef type, int dataIndex)
	{
		if (dataIndex < 0)
		{
			return null;
		}
		ReadOnlySpan<byte> defaultData = _p.Meta.DefaultData;
		if (dataIndex >= defaultData.Length)
		{
			return null;
		}
		int pos = dataIndex;
		try
		{
			byte b = type.Code;
			if (b == 17 && type.TypeDef >= 0 && _p.Types[type.TypeDef].IsEnum)
			{
				b = UnderlyingCode(type.TypeDef);
			}
			switch (b)
			{
			case 2:
				return defaultData[pos] != 0;
			case 5:
				return defaultData[pos];
			case 4:
				return (sbyte)defaultData[pos];
			case 3:
				return (char)BinaryPrimitives.ReadUInt16LittleEndian(defaultData.Slice(pos));
			case 6:
				return BinaryPrimitives.ReadInt16LittleEndian(defaultData.Slice(pos));
			case 7:
				return BinaryPrimitives.ReadUInt16LittleEndian(defaultData.Slice(pos));
			case 8:
				return CompressedInt32(defaultData, ref pos);
			case 9:
				return CompressedUInt32(defaultData, ref pos);
			case 10:
				return BinaryPrimitives.ReadInt64LittleEndian(defaultData.Slice(pos));
			case 11:
				return BinaryPrimitives.ReadUInt64LittleEndian(defaultData.Slice(pos));
			case 12:
				return BinaryPrimitives.ReadSingleLittleEndian(defaultData.Slice(pos));
			case 13:
				return BinaryPrimitives.ReadDoubleLittleEndian(defaultData.Slice(pos));
			case 14:
			{
				int num = CompressedInt32(defaultData, ref pos);
				if (num < 0)
				{
					return null;
				}
				return Encoding.UTF8.GetString(defaultData.Slice(pos, num));
			}
			default:
				return null;
			}
		}
		catch (ArgumentOutOfRangeException)
		{
			return null;
		}
	}

	public byte UnderlyingCode(int enumTypeDef)
	{
		TypeDef typeDef = _p.Meta.Types[enumTypeDef];
		for (int i = 0; i < typeDef.FieldCount; i++)
		{
			int num = typeDef.FieldStart + i;
			if ((_p.FieldAttributes(num) & 0x10) == 0)
			{
				return _p.TypeTable.Get(_p.Meta.Fields[num].TypeIndex).Code;
			}
		}
		return 8;
	}

	private static uint CompressedUInt32(ReadOnlySpan<byte> b, ref int pos)
	{
		byte b2 = b[pos++];
		if ((b2 & 0x80) == 0)
		{
			return b2;
		}
		switch (b2)
		{
		case 240:
		{
			uint result3 = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(pos));
			pos += 4;
			return result3;
		}
		case 254:
			return 4294967294u;
		case byte.MaxValue:
			return uint.MaxValue;
		default:
			if ((b2 & 0xC0) == 128)
			{
				int result = ((b2 & 0x3F) << 8) | b[pos];
				pos++;
				return (uint)result;
			}
			if ((b2 & 0xE0) == 192)
			{
				int result2 = ((b2 & 0x1F) << 24) | (b[pos] << 16) | (b[pos + 1] << 8) | b[pos + 2];
				pos += 3;
				return (uint)result2;
			}
			throw new ArgumentOutOfRangeException("b", "bad compressed integer");
		}
	}

	private static int CompressedInt32(ReadOnlySpan<byte> b, ref int pos)
	{
		uint num = CompressedUInt32(b, ref pos);
		if (num == uint.MaxValue)
		{
			return int.MinValue;
		}
		bool num2 = (num & 1) != 0;
		num >>= 1;
		if (!num2)
		{
			return (int)num;
		}
		return (int)(0 - (num + 1));
	}

	public string Format(TypeRef type, object? value)
	{
		if (value == null)
		{
			byte code = type.Code;
			if ((code != 14 && code != 18 && code != 28) || 1 == 0)
			{
				return "default";
			}
			return "null";
		}
		if (type.Code == 17 && type.TypeDef >= 0 && _p.Types[type.TypeDef].IsEnum)
		{
			long num = Convert.ToInt64(value, CultureInfo.InvariantCulture);
			string text = EnumMember(type.TypeDef, num);
			string text2 = _p.TypeTable.Name(type);
			if (text != null)
			{
				return text2 + "." + text;
			}
			if (num != 0L)
			{
				return $"({text2}){num}";
			}
			return "default";
		}
		if (!(value is bool))
		{
			if (!(value is char c))
			{
				if (!(value is string s))
				{
					if (!(value is float f))
					{
						if (!(value is double d))
						{
							if (value is IFormattable formattable)
							{
								return formattable.ToString(null, CultureInfo.InvariantCulture);
							}
							return value.ToString() ?? "null";
						}
						return double.IsNaN(d) ? "double.NaN" : (double.IsPositiveInfinity(d) ? "double.PositiveInfinity" : (double.IsNegativeInfinity(d) ? "double.NegativeInfinity" : d.ToString("R", CultureInfo.InvariantCulture)));
					}
					return float.IsNaN(f) ? "float.NaN" : (float.IsPositiveInfinity(f) ? "float.PositiveInfinity" : (float.IsNegativeInfinity(f) ? "float.NegativeInfinity" : (f.ToString("R", CultureInfo.InvariantCulture) + "f")));
				}
				return "\"" + EscapeString(s) + "\"";
			}
			return "'" + EscapeChar(c) + "'";
		}
		return ((bool)value) ? "true" : "false";
	}

	private string? EnumMember(int enumTypeDef, long value)
	{
		lock (this)
		{
			return EnumMemberLocked(enumTypeDef, value);
		}
	}

	private string? EnumMemberLocked(int enumTypeDef, long value)
	{
		if (_enumNames == null)
		{
			_enumNames = new Dictionary<(int, long), string>();
		}
		if (!_enumNames.TryGetValue((enumTypeDef, value), out string value2))
		{
			value2 = null;
			TypeDef typeDef = _p.Meta.Types[enumTypeDef];
			TypeRef type = new TypeRef
			{
				Code = UnderlyingCode(enumTypeDef)
			};
			for (int i = 0; i < typeDef.FieldCount; i++)
			{
				if (value2 != null)
				{
					break;
				}
				int fieldIndex = typeDef.FieldStart + i;
				if ((_p.FieldAttributes(fieldIndex) & 0x40) != 0 && TryFieldDefault(fieldIndex, out var def))
				{
					object obj = Read(type, def.DataIndex);
					if (obj != null && Convert.ToInt64(obj, CultureInfo.InvariantCulture) == value)
					{
						value2 = _p.FieldDisplayName(fieldIndex);
					}
				}
			}
			_enumNames[(enumTypeDef, value)] = value2;
		}
		return value2;
	}

	public static string EscapeString(string s)
	{
		StringBuilder stringBuilder = new StringBuilder(s.Length + 8);
		foreach (char c in s)
		{
			stringBuilder.Append((c == '"') ? "\\\"" : EscapeChar(c));
		}
		return stringBuilder.ToString();
	}

	private static string EscapeChar(char c)
	{
		if (c < ' ')
		{
			return c switch
			{
				'\n' => "\\n", 
				'\r' => "\\r", 
				'\t' => "\\t", 
				'\0' => "\\0", 
				'\a' => "\\a", 
				'\b' => "\\b", 
				'\f' => "\\f", 
				'\v' => "\\v", 
				_ => $"\\u{c:X4}", 
			};
		}
		return c switch
		{
			'\\' => "\\\\", 
			'\'' => "\\'", 
			_ => c.ToString(), 
		};
	}
}
