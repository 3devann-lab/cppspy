using System.Runtime.CompilerServices;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed record CsType(CsKind Kind, string Name = "", int Bits = 0, bool Signed = true, TypeRef? Ref = null)
{
	public bool IsKnown => Kind != CsKind.Unknown;

	public bool IsInteger
	{
		get
		{
			CsKind kind = Kind;
			if (kind - 2 <= CsKind.Void)
			{
				return true;
			}
			return false;
		}
	}

	public bool IsFloating
	{
		get
		{
			CsKind kind = Kind;
			if (kind - 4 <= CsKind.Void)
			{
				return true;
			}
			return false;
		}
	}

	public bool IsReference => Kind == CsKind.Ref;

	public bool IsStruct => Kind == CsKind.Struct;

	public int TypeDef => Ref?.TypeDef ?? (-1);

	public static readonly CsType Unknown = new CsType(CsKind.Unknown);

	public static readonly CsType Void = new CsType(CsKind.Void, "void");

	public static readonly CsType Bool = new CsType(CsKind.Bool, "bool", 8, Signed: false);

	public static readonly CsType Int8 = new CsType(CsKind.Int, "sbyte", 8);

	public static readonly CsType UInt8 = new CsType(CsKind.Int, "byte", 8, Signed: false);

	public static readonly CsType Int16 = new CsType(CsKind.Int, "short", 16);

	public static readonly CsType UInt16 = new CsType(CsKind.Int, "ushort", 16, Signed: false);

	public static readonly CsType Char = new CsType(CsKind.Int, "char", 16, Signed: false);

	public static readonly CsType Int32 = new CsType(CsKind.Int, "int", 32);

	public static readonly CsType UInt32 = new CsType(CsKind.Int, "uint", 32, Signed: false);

	public static readonly CsType Int64 = new CsType(CsKind.Int, "long", 64);

	public static readonly CsType UInt64 = new CsType(CsKind.Int, "ulong", 64, Signed: false);

	public static readonly CsType IntPtr = new CsType(CsKind.Int, "IntPtr", 64);

	public static readonly CsType Single = new CsType(CsKind.Float, "float", 32);

	public static readonly CsType Double = new CsType(CsKind.Double, "double", 64);

	public static readonly CsType String = new CsType(CsKind.Ref, "string", 64, Signed: false);

	public static readonly CsType Object = new CsType(CsKind.Ref, "object", 64, Signed: false);

	[CompilerGenerated]
	private CsType(CsType original)
	{
		Kind = original.Kind;
		Name = original.Name;
		Bits = original.Bits;
		Signed = original.Signed;
		Ref = original.Ref;
	}
}
