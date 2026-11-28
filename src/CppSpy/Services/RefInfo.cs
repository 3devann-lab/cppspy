using System;
using System.Text;
using CppSpy.Core;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.App.Services;

public static class RefInfo
{
	public static string? Describe(Workspace ws, CodeRef r)
	{
		Il2CppProgram il2Cpp = ws.Il2Cpp;
		if (il2Cpp == null)
		{
			return null;
		}
		try
		{
			switch (r.Kind)
			{
			case RefKind.Type:
				if (r.Id >= 0 && r.Id < il2Cpp.Types.Length)
				{
					TypeInfo typeInfo = il2Cpp.Types[r.Id];
					string value = ((typeInfo.ImageIndex >= 0) ? il2Cpp.Images[typeInfo.ImageIndex].Name : "");
					return $"{il2Cpp.Index.KindOf(r.Id).ToString().ToLowerInvariant()} {il2Cpp.TypeName(r.Id)}\n{value}  ·  {typeInfo.Def.MethodCount} methods, {typeInfo.Def.FieldCount} fields\nCtrl+click to open";
				}
				break;
			case RefKind.Method:
			case RefKind.GenericMethod:
				if (r.Id >= 0 && r.Id < il2Cpp.Methods.Length)
				{
					MethodInfo methodInfo = il2Cpp.Methods[r.Id];
					StringBuilder stringBuilder = new StringBuilder();
					stringBuilder.Append(il2Cpp.Index.MethodSignature(methodInfo)).Append('\n').Append(il2Cpp.TypeName(methodInfo.TypeIndex));
					if (methodInfo.Address != 0L)
					{
						StringBuilder stringBuilder2 = stringBuilder;
						StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
						handler.AppendLiteral("\nVA 0x");
						handler.AppendFormatted(methodInfo.Address, "X");
						stringBuilder2.Append(ref handler);
					}
					else
					{
						stringBuilder.Append("\n(no native code: abstract or shared)");
					}
					return stringBuilder.ToString();
				}
				break;
			case RefKind.Field:
			{
				if (r.Id < 0 || r.Id >= il2Cpp.Meta.Fields.Length)
				{
					break;
				}
				FieldDef fieldDef = il2Cpp.Meta.Fields[r.Id];
				int num = il2Cpp.Index.FieldOwner(r.Id);
				string text = "";
				if (num >= 0)
				{
					int fieldInTypeIndex = r.Id - il2Cpp.Meta.Types[num].FieldStart;
					int num2 = il2Cpp.FieldOffset(num, fieldInTypeIndex);
					if (num2 >= 0 && (il2Cpp.FieldAttributes(r.Id) & 0x50) == 0)
					{
						text = $"  ·  offset 0x{num2:X}";
					}
				}
				return il2Cpp.TypeTable.Name(fieldDef.TypeIndex) + " " + il2Cpp.Meta.GetString(fieldDef.NameIndex) + text;
			}
			case RefKind.Property:
			case RefKind.Event:
				break;
			}
		}
		catch (ArgumentOutOfRangeException)
		{
		}
		return null;
	}
}
