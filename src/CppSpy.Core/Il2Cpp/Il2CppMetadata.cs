using System;
using System.Collections.Concurrent;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public sealed class Il2CppMetadata
{
	private readonly ConcurrentDictionary<int, string> _strings = new ConcurrentDictionary<int, string>();

	public required int Version { get; init; }

	public required byte[] Data { get; init; }

	public required int StringOffset { get; init; }

	public required int StringSize { get; init; }

	public required int StringLiteralDataOffset { get; init; }

	public required int DefaultDataOffset { get; init; }

	public required int DefaultDataSize { get; init; }

	public int AttributeDataOffset { get; init; }

	public int AttributeDataSize { get; init; }

	public required TypeDef[] Types { get; init; }

	public required MethodDef[] Methods { get; init; }

	public required FieldDef[] Fields { get; init; }

	public required ParamDef[] Parameters { get; init; }

	public required PropertyDef[] Properties { get; init; }

	public required EventDef[] Events { get; init; }

	public required GenericContainerDef[] GenericContainers { get; init; }

	public required GenericParamDef[] GenericParams { get; init; }

	public required int[] GenericConstraints { get; init; }

	public required int[] NestedTypes { get; init; }

	public required int[] Interfaces { get; init; }

	public required uint[] VtableMethods { get; init; }

	public required InterfaceOffsetPair[] InterfaceOffsets { get; init; }

	public required ImageDef[] Images { get; init; }

	public required AssemblyDef[] Assemblies { get; init; }

	public required FieldDefault[] FieldDefaults { get; init; }

	public required ParamDefault[] ParamDefaults { get; init; }

	public required StringLiteralDef[] StringLiterals { get; init; }

	public required FieldRef[] FieldRefs { get; init; }

	public MetadataRecoveryReport? Recovery { get; set; }

	public ReadOnlySpan<byte> DefaultData => Data.AsSpan(DefaultDataOffset, Math.Max(0, Math.Min(DefaultDataSize, Data.Length - DefaultDataOffset)));

	public string GetString(int index)
	{
		if (index < 0 || index >= StringSize)
		{
			return "";
		}
		if (_strings.TryGetValue(index, out string value))
		{
			return value;
		}
		int num = StringOffset + index;
		int i;
		for (i = num; i < Data.Length && Data[i] != 0; i++)
		{
		}
		value = Encoding.UTF8.GetString(Data, num, i - num);
		_strings[index] = value;
		return value;
	}

	public string GetStringLiteral(int index)
	{
		if (index < 0 || index >= StringLiterals.Length)
		{
			return "";
		}
		StringLiteralDef stringLiteralDef = StringLiterals[index];
		int num = StringLiteralDataOffset + stringLiteralDef.DataIndex;
		if (stringLiteralDef.DataIndex < 0 || num < 0 || num + stringLiteralDef.Length > Data.Length)
		{
			return "";
		}
		return Encoding.UTF8.GetString(Data, num, (int)stringLiteralDef.Length);
	}

	public string TypeName(int typeDefIndex)
	{
		return GetString(Types[typeDefIndex].NameIndex);
	}

	public string TypeNamespace(int typeDefIndex)
	{
		return GetString(Types[typeDefIndex].NamespaceIndex);
	}
}
