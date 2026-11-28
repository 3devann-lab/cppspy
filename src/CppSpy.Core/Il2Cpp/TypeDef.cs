namespace CppSpy.Core.Il2Cpp;

public readonly record struct TypeDef(int NameIndex, int NamespaceIndex, int ByvalTypeIndex, int DeclaringTypeIndex, int ParentIndex, int ElementTypeIndex, int GenericContainerIndex, uint Flags, int FieldStart, int MethodStart, int EventStart, int PropertyStart, int NestedTypesStart, int InterfacesStart, int VtableStart, int InterfaceOffsetsStart, ushort MethodCount, ushort PropertyCount, ushort FieldCount, ushort EventCount, ushort NestedTypeCount, ushort VtableCount, ushort InterfacesCount, ushort InterfaceOffsetsCount, uint Bitfield, uint Token)
{
	public bool IsValueType => (Bitfield & 1) != 0;

	public bool IsEnum => (Bitfield & 2) != 0;

	public bool HasFinalizer => (Bitfield & 4) != 0;

	public bool HasCctor => (Bitfield & 8) != 0;

	public bool IsBlittable => (Bitfield & 0x10) != 0;
}
