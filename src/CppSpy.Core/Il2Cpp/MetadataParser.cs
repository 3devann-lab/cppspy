using System;
using System.Buffers.Binary;
using System.IO;

namespace CppSpy.Core.Il2Cpp;

public static class MetadataParser
{
	private enum H
	{
		StringLiteral,
		StringLiteralData,
		String,
		Events,
		Properties,
		Methods,
		ParameterDefaultValues,
		FieldDefaultValues,
		FieldAndParameterDefaultValueData,
		FieldMarshaledSizes,
		Parameters,
		Fields,
		GenericParameters,
		GenericParameterConstraints,
		GenericContainers,
		NestedTypes,
		Interfaces,
		VtableMethods,
		InterfaceOffsets,
		TypeDefinitions,
		Images,
		Assemblies,
		FieldRefs,
		ReferencedAssemblies,
		AttributeData,
		AttributeDataRange,
		UnresolvedIndirectCallParameterTypes,
		UnresolvedIndirectCallParameterRanges,
		WindowsRuntimeTypeNames,
		WindowsRuntimeStrings,
		ExportedTypeDefinitions
	}

	public const uint Sanity = 4205910959u;

	private static bool UsesModernAttributeTable(int version)
	{
		return version >= 29;
	}

	public static Result<Il2CppMetadata> Parse(byte[] data)
	{
		if (data.Length < 16)
		{
			return Result<Il2CppMetadata>.Fail("The file is too small to be a global-metadata.dat.");
		}
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(data);
		if (num != 4205910959u)
		{
			return Result<Il2CppMetadata>.Fail($"This is not a standard global-metadata.dat (magic 0x{num:X8}, expected 0xFAB11BAF). " + "The game probably encrypts or obfuscates its metadata; decrypt it first (for example from a memory dump).");
		}
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
		try
		{
			Result<Il2CppMetadata> result;
			switch (num2)
			{
			case 27:
			case 29:
			case 30:
			case 31:
			case 32:
			case 33:
			case 34:
			case 35:
			case 36:
			case 37:
			case 38:
				result = ParseModern(data, num2);
				break;
			case 39:
				result = MetadataParserV39.Parse(data, num2);
				break;
			case 24:
			case 25:
			case 26:
				result = Result<Il2CppMetadata>.Fail($"Metadata version {num2} (Unity 2019.x) is not supported yet. Versions 27 to 39 are (28 untested; 39 only partially).");
				break;
			case 28:
				result = Result<Il2CppMetadata>.Fail("Metadata version 28 is untested (no sample to verify its header layout against); version 27 is supported.");
				break;
			default:
				result = Result<Il2CppMetadata>.Fail($"Unsupported metadata version {num2}.");
				break;
			}
			return result;
		}
		catch (Exception ex) when (((ex is ArgumentOutOfRangeException || ex is OverflowException || ex is InvalidDataException || ex is IndexOutOfRangeException) ? 1 : 0) != 0)
		{
			return Result<Il2CppMetadata>.Fail($"Corrupt global-metadata.dat (version {num2}): {ex.Message}");
		}
	}

	private static Result<Il2CppMetadata> ParseModern(byte[] d, int version)
	{
		int num = (BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8)) - 8) / 8;
		if (num < 31)
		{
			return Result<Il2CppMetadata>.Fail($"Metadata header of version {version} has {num} tables; expected at least 31.");
		}
		int structSize = ((version >= 31) ? 36 : 32);
		TypeDef[] types = Read<TypeDef>(H.TypeDefinitions, 88, (MetaCursor c) => new TypeDef(c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.U32(), c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.U16(), c.U16(), c.U16(), c.U16(), c.U16(), c.U16(), c.U16(), c.U16(), c.U32(), c.U32()));
		MethodDef[] methods = Read<MethodDef>(H.Methods, structSize, delegate(MetaCursor c)
		{
			int nameIndex = c.I32();
			int declaringType = c.I32();
			int returnType = c.I32();
			uint returnParameterToken = ((version >= 31) ? c.U32() : 0u);
			int parameterStart = c.I32();
			int genericContainerIndex = c.I32();
			uint token = c.U32();
			return new MethodDef(nameIndex, declaringType, returnType, returnParameterToken, parameterStart, genericContainerIndex, token, c.U16(), c.U16(), c.U16(), c.U16());
		});
		(int Off, int Size) tuple = Tab(H.String);
		int item = tuple.Off;
		int item2 = tuple.Size;
		int item3 = Tab(H.StringLiteralData).Off;
		var (defaultDataOffset, defaultDataSize) = Tab(H.FieldAndParameterDefaultValueData);
		var (num2, num3) = Tab(H.AttributeData);
		Tab(H.AttributeDataRange);
		bool flag = UsesModernAttributeTable(version);
		return Result<Il2CppMetadata>.Ok(new Il2CppMetadata
		{
			Version = version,
			Data = d,
			StringOffset = item,
			StringSize = item2,
			StringLiteralDataOffset = item3,
			DefaultDataOffset = defaultDataOffset,
			DefaultDataSize = defaultDataSize,
			AttributeDataOffset = (flag ? num2 : 0),
			AttributeDataSize = (flag ? num3 : 0),
			Types = types,
			Methods = methods,
			Fields = Read<FieldDef>(H.Fields, 12, (MetaCursor c) => new FieldDef(c.I32(), c.I32(), c.U32())),
			Parameters = Read<ParamDef>(H.Parameters, 12, (MetaCursor c) => new ParamDef(c.I32(), c.U32(), c.I32())),
			Properties = Read<PropertyDef>(H.Properties, 20, (MetaCursor c) => new PropertyDef(c.I32(), c.I32(), c.I32(), c.U32(), c.U32())),
			Events = Read<EventDef>(H.Events, 24, (MetaCursor c) => new EventDef(c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.U32())),
			GenericContainers = Read<GenericContainerDef>(H.GenericContainers, 16, (MetaCursor c) => new GenericContainerDef(c.I32(), c.I32(), c.I32(), c.I32())),
			GenericParams = Read<GenericParamDef>(H.GenericParameters, 16, (MetaCursor c) => new GenericParamDef(c.I32(), c.I32(), c.I16(), c.I16(), c.U16(), c.U16())),
			GenericConstraints = Read<int>(H.GenericParameterConstraints, 4, (MetaCursor c) => c.I32()),
			NestedTypes = Read<int>(H.NestedTypes, 4, (MetaCursor c) => c.I32()),
			Interfaces = Read<int>(H.Interfaces, 4, (MetaCursor c) => c.I32()),
			VtableMethods = Read<uint>(H.VtableMethods, 4, (MetaCursor c) => c.U32()),
			InterfaceOffsets = Read<InterfaceOffsetPair>(H.InterfaceOffsets, 8, (MetaCursor c) => new InterfaceOffsetPair(c.I32(), c.I32())),
			Images = Read<ImageDef>(H.Images, 40, (MetaCursor c) => new ImageDef(c.I32(), c.I32(), c.I32(), c.U32(), c.I32(), c.U32(), c.I32(), c.U32(), c.I32(), c.U32())),
			Assemblies = Read<AssemblyDef>(H.Assemblies, 64, (MetaCursor c) => new AssemblyDef(c.I32(), c.U32(), c.I32(), c.I32(), c.I32(), c.I32(), c.I32(), c.U32(), c.I32(), c.U32(), c.I32(), c.I32(), c.I32(), c.I32())),
			FieldDefaults = Read<FieldDefault>(H.FieldDefaultValues, 12, (MetaCursor c) => new FieldDefault(c.I32(), c.I32(), c.I32())),
			ParamDefaults = Read<ParamDefault>(H.ParameterDefaultValues, 12, (MetaCursor c) => new ParamDefault(c.I32(), c.I32(), c.I32())),
			StringLiterals = Read<StringLiteralDef>(H.StringLiteral, 8, (MetaCursor c) => new StringLiteralDef(c.U32(), c.I32())),
			FieldRefs = Read<FieldRef>(H.FieldRefs, 8, (MetaCursor c) => new FieldRef(c.I32(), c.I32()))
		});
		T[] Read<T>(H h, int num6, Func<MetaCursor, T> read)
		{
			var (num4, num5) = Tab(h);
			if (num5 % num6 != 0)
			{
				throw new InvalidDataException($"table {h}: size {num5} is not a multiple of the struct size {num6} (metadata version {version} layout differs from the one assumed)");
			}
			T[] array = new T[num5 / num6];
			MetaCursor metaCursor = new MetaCursor(d, num4);
			for (int i = 0; i < array.Length; i++)
			{
				metaCursor.Pos = num4 + i * num6;
				array[i] = read(metaCursor);
			}
			return array;
		}
		(int Off, int Size) Tab(H h)
		{
			int num4 = 8 + 8 * (int)h;
			int num5 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num4));
			int num6 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num4 + 4));
			if (num5 < 0 || num6 < 0 || (long)num5 + (long)num6 > d.Length)
			{
				throw new InvalidDataException($"table {h} (offset {num5}, size {num6}) lies outside the file");
			}
			return (Off: num5, Size: num6);
		}
	}
}
