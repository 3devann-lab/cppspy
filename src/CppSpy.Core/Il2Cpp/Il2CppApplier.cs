using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public static class Il2CppApplier
{
	public static ApplyStats Apply(BinaryImage image, Il2CppProgram prog)
	{
		Dictionary<ulong, Function> byAddr = new Dictionary<ulong, Function>(image.Functions.Count);
		foreach (Function function3 in image.Functions)
		{
			byAddr.TryAdd(function3.Addr, function3);
		}
		int num = 0;
		int num2 = 0;
		int created = 0;
		List<Function> added = new List<Function>();
		MethodInfo[] methods = prog.Methods;
		foreach (MethodInfo methodInfo in methods)
		{
			if (methodInfo.Address != 0L)
			{
				Function function = Ensure(methodInfo.Address, "");
				function.Name = prog.MethodSymbol(methodInfo);
				function.Demangled = prog.MethodDisplay(methodInfo);
				function.Il2CppMethod = methodInfo.Index;
				num++;
			}
		}
		for (int j = 0; j < prog.GenericMethods.Length; j++)
		{
			GenericMethodInfo genericMethodInfo = prog.GenericMethods[j];
			if (genericMethodInfo.Address != 0L && (!byAddr.TryGetValue(genericMethodInfo.Address, out Function value) || value.Il2CppMethod < 0))
			{
				Function function2 = Ensure(genericMethodInfo.Address, "");
				if (function2.Il2CppGeneric < 0)
				{
					function2.Name = prog.GenericMethodSymbol(genericMethodInfo);
					function2.Demangled = prog.GenericMethodDisplay(genericMethodInfo);
					function2.Il2CppGeneric = j;
					num2++;
				}
			}
		}
		if (added.Count > 0)
		{
			List<Function> list = new List<Function>(image.Functions.Count + added.Count);
			list.AddRange(image.Functions);
			list.AddRange(added);
			list.Sort((Function a, Function b) => a.Addr.CompareTo(b.Addr));
			for (int num3 = 0; num3 < list.Count; num3++)
			{
				if (list[num3].Size == 0L)
				{
					Section section = image.SectionAt(list[num3].Addr);
					ulong num4 = (((object)section == null) ? (list[num3].Addr + 4) : (section.Addr + section.Size));
					if (num3 + 1 < list.Count && list[num3 + 1].Addr < num4)
					{
						num4 = list[num3 + 1].Addr;
					}
					list[num3].Size = num4 - list[num3].Addr;
				}
			}
			image.Functions = list;
		}
		image.Il2Cpp = prog;
		image.Labeler = prog.DescribeUsage;
		return new ApplyStats(num, num2, created);
		Function Ensure(ulong addr, string name)
		{
			if (byAddr.TryGetValue(addr, out Function value2))
			{
				return value2;
			}
			value2 = new Function
			{
				Addr = addr,
				Name = name
			};
			byAddr[addr] = value2;
			added.Add(value2);
			created++;
			return value2;
		}
	}

	public static string GenericMethodSymbol(this Il2CppProgram prog, GenericMethodInfo g)
	{
		MethodInfo methodInfo = prog.Methods[g.MethodDefIndex];
		TypeInfo typeInfo = prog.Types[methodInfo.TypeIndex];
		StringBuilder stringBuilder = new StringBuilder();
		if (typeInfo.Namespace.Length > 0)
		{
			stringBuilder.Append(typeInfo.Namespace).Append('.');
		}
		stringBuilder.Append(prog.TypeTable.DefinitionName(methodInfo.TypeIndex, full: false, withGenericParams: false));
		if (g.ClassArgs.Length != 0)
		{
			stringBuilder.Append('<').Append(string.Join(", ", g.ClassArgs.Select((TypeRef a) => prog.TypeTable.Name(a)))).Append('>');
		}
		stringBuilder.Append("$$").Append(methodInfo.Name);
		if (g.MethodArgs.Length != 0)
		{
			stringBuilder.Append('<').Append(string.Join(", ", g.MethodArgs.Select((TypeRef a) => prog.TypeTable.Name(a)))).Append('>');
		}
		return stringBuilder.ToString();
	}
}
