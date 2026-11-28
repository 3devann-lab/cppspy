using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using CppSpy.Core.Analysis;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Explorer;

public static class ExplorerBuilder
{
	public const int PageSize = 1000;

	private static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase;

	private const int ScriptBucketThreshold = 400;

	public static IReadOnlyList<ExplorerNode> Scripts(Il2CppProgram p)
	{
		return (from n in (from im in p.Images
				where im.TypeCount > 0
				orderby AssemblyPriority(im.Name)
				select im).ThenBy<ImageInfo, string>((ImageInfo im) => im.Name, Ci).Select(delegate(ImageInfo im)
			{
				List<int> types = (from t in Enumerable.Range(im.FirstType, im.TypeCount)
					where t < p.Types.Length && p.Types[t].DeclaringIndex < 0 && !IsCompilerGenerated(p.Types[t].Name)
					select t).OrderBy<int, string>((int t) => p.Types[t].Name, Ci).ToList();
				return new ExplorerNode
				{
					Kind = NodeKind.Assembly,
					Title = im.ShortName,
					Detail = $"{types.Count:N0} scripts",
					Count = types.Count,
					Tag = im,
					Expanded = (AssemblyPriority(im.Name) == 0 && types.Count <= 400),
					Loader = () => ScriptList(p, types)
				};
			})
			where n.Count > 0
			select n).ToList();
	}

	private static bool IsCompilerGenerated(string name)
	{
		if (!name.StartsWith('<'))
		{
			return name.Contains("<>");
		}
		return true;
	}

	public static IReadOnlyList<int> AllScriptTypeDefs(Il2CppProgram p)
	{
		return (from t in p.Images.SelectMany((ImageInfo im) => Enumerable.Range(im.FirstType, im.TypeCount))
			where t < p.Types.Length && p.Types[t].DeclaringIndex < 0 && !IsCompilerGenerated(p.Types[t].Name)
			select t).ToList();
	}

	private static IReadOnlyList<ExplorerNode> ScriptList(Il2CppProgram p, List<int> types)
	{
		if (types.Count <= 400)
		{
			return types.Select((int t) => ScriptNode(p, t)).ToList();
		}
		return (from t in types
			group t by char.ToUpperInvariant(p.Types[t].Name.FirstOrDefault('#')) into g
			orderby g.Key
			select g).Select(delegate(IGrouping<char, int> g)
		{
			List<int> items = g.ToList();
			return new ExplorerNode
			{
				Kind = NodeKind.Group,
				Title = g.Key.ToString(),
				Detail = items.Count.ToString("N0", CultureInfo.InvariantCulture),
				Count = items.Count,
				Loader = () => items.Select((int t) => ScriptNode(p, t)).ToList()
			};
		}).ToList();
	}

	private static ExplorerNode ScriptNode(Il2CppProgram p, int typeDef)
	{
		TypeInfo typeInfo = p.Types[typeDef];
		string text = TypeTable.StripArity(typeInfo.RawName);
		string detail = ((typeInfo.Namespace.Length > 0) ? typeInfo.Namespace : "");
		return new ExplorerNode
		{
			Kind = NodeKind.Script,
			Title = text + ".cs",
			Detail = detail,
			Tag = new ScriptTag(typeDef)
		};
	}

	public static IReadOnlyList<ExplorerNode> SearchScripts(Il2CppProgram p, string query, int limit = 500)
	{
		List<(int Priority, string Name, int Type)> list = new List<(int Priority, string Name, int Type)>();
		ImageInfo[] images = p.Images;
		foreach (ImageInfo imageInfo in images)
		{
			int item = AssemblyPriority(imageInfo.Name);
			for (int j = imageInfo.FirstType; j < imageInfo.FirstType + imageInfo.TypeCount && j < p.Types.Length; j++)
			{
				TypeInfo typeInfo = p.Types[j];
				if (typeInfo.DeclaringIndex < 0 && !IsCompilerGenerated(typeInfo.Name) && (typeInfo.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || typeInfo.Namespace.Contains(query, StringComparison.OrdinalIgnoreCase)))
				{
					list.Add((item, typeInfo.Name, j));
				}
			}
		}
		return list.OrderBy(h => h.Priority).ThenBy(h => h.Name, Ci).Take(limit)
			.Select(h => ScriptNode(p, h.Type)).ToList();
	}

	public static IReadOnlyList<ExplorerNode> Types(Il2CppProgram p)
	{
		ProgramIndex ix = p.Index;
		return (from im in (from im in p.Images
				where im.TypeCount > 0
				orderby AssemblyPriority(im.Name)
				select im).ThenBy<ImageInfo, string>((ImageInfo im) => im.Name, Ci)
			select AssemblyNode(p, ix, im)).ToList();
	}

	private static int AssemblyPriority(string name)
	{
		if (!name.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase))
		{
			if (!name.StartsWith("mscorlib", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("System", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("Mono", StringComparison.OrdinalIgnoreCase))
			{
				if (!name.StartsWith("Unity", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase))
				{
					return 1;
				}
				return 2;
			}
			return 3;
		}
		return 0;
	}

	private static ExplorerNode AssemblyNode(Il2CppProgram p, ProgramIndex ix, ImageInfo im)
	{
		List<int> topLevel = (from t in Enumerable.Range(im.FirstType, im.TypeCount)
			where t < p.Types.Length && p.Types[t].DeclaringIndex < 0
			select t).ToList();
		return new ExplorerNode
		{
			Kind = NodeKind.Assembly,
			Title = im.ShortName,
			Detail = $"{topLevel.Count:N0} types",
			Count = topLevel.Count,
			Tag = im,
			Expanded = (AssemblyPriority(im.Name) == 0),
			Loader = delegate
			{
				List<ExplorerNode> list = new List<ExplorerNode>();
				foreach (IGrouping<string, int> item in (from t in topLevel
					where p.Types[t].Namespace.Length > 0
					group t by p.Types[t].Namespace).OrderBy<IGrouping<string, int>, string>((IGrouping<string, int> g) => g.Key, Ci))
				{
					List<int> types = item.ToList();
					list.Add(new ExplorerNode
					{
						Kind = NodeKind.Namespace,
						Title = item.Key,
						Detail = types.Count.ToString("N0", CultureInfo.InvariantCulture),
						Count = types.Count,
						Loader = () => (from t in types.OrderBy<int, string>((int t) => p.Types[t].Name, Ci)
							select TypeNode(p, ix, t)).ToList()
					});
				}
				list.AddRange(from t in topLevel.Where((int t) => p.Types[t].Namespace.Length == 0).OrderBy<int, string>((int t) => p.Types[t].Name, Ci)
					select TypeNode(p, ix, t));
				return list;
			}
		};
	}

	private static NodeKind KindFor(TypeKind k)
	{
		return k switch
		{
			TypeKind.Interface => NodeKind.Interface, 
			TypeKind.Enum => NodeKind.Enum, 
			TypeKind.Struct => NodeKind.Struct, 
			TypeKind.Delegate => NodeKind.Delegate, 
			TypeKind.StaticClass => NodeKind.StaticClass, 
			_ => NodeKind.Class, 
		};
	}

	public static ExplorerNode TypeNode(Il2CppProgram p, ProgramIndex ix, int typeDef)
	{
		TypeInfo typeInfo = p.Types[typeDef];
		bool flag = typeInfo.Def.FieldCount + typeInfo.Def.MethodCount + typeInfo.Def.PropertyCount + typeInfo.Def.EventCount + typeInfo.Nested.Count > 0;
		string text = p.TypeTable.DefinitionName(typeDef, full: false, withGenericParams: true);
		int num = LastTopLevelDot(text);
		if (num >= 0)
		{
			text = text.Substring(num + 1);
		}
		return new ExplorerNode
		{
			Kind = KindFor(ix.KindOf(typeDef)),
			Title = text,
			Tag = new TypeTag(typeDef),
			Loader = (flag ? ((Func<IReadOnlyList<ExplorerNode>>)(() => Members(p, ix, typeDef))) : null)
		};
	}

	private static int LastTopLevelDot(string s)
	{
		int num = 0;
		for (int num2 = s.Length - 1; num2 >= 0; num2--)
		{
			if (s[num2] == '>')
			{
				num++;
			}
			else if (s[num2] == '<')
			{
				num--;
			}
			else if (s[num2] == '.' && num == 0)
			{
				return num2;
			}
		}
		return -1;
	}

	private static IReadOnlyList<ExplorerNode> Members(Il2CppProgram p, ProgramIndex ix, int typeDef)
	{
		Il2CppMetadata meta = p.Meta;
		TypeDef typeDef2 = meta.Types[typeDef];
		List<ExplorerNode> list = new List<ExplorerNode>();
		foreach (int item in p.Types[typeDef].Nested.OrderBy<int, string>((int n) => p.Types[n].Name, Ci))
		{
			list.Add(TypeNode(p, ix, item));
		}
		for (int num = 0; num < typeDef2.FieldCount; num++)
		{
			int num2 = typeDef2.FieldStart + num;
			if (num2 >= 0 && num2 < meta.Fields.Length)
			{
				FieldDef fieldDef = meta.Fields[num2];
				if (!(meta.GetString(fieldDef.NameIndex) == "value__"))
				{
					list.Add(new ExplorerNode
					{
						Kind = NodeKind.Field,
						Tag = new FieldTag(num2),
						Title = p.FieldDisplayName(num2) + " : " + p.TypeTable.Name(fieldDef.TypeIndex)
					});
				}
			}
		}
		for (int num3 = 0; num3 < typeDef2.PropertyCount; num3++)
		{
			int num4 = typeDef2.PropertyStart + num3;
			if (num4 >= 0 && num4 < meta.Properties.Length)
			{
				PropertyDef propertyDef = meta.Properties[num4];
				int num5 = ((propertyDef.Get >= 0) ? (typeDef2.MethodStart + propertyDef.Get) : ((propertyDef.Set >= 0) ? (typeDef2.MethodStart + propertyDef.Set) : (-1)));
				if (num5 >= 0 && num5 < p.Methods.Length)
				{
					int typeIndex = ((propertyDef.Get >= 0) ? p.Methods[num5].Def.ReturnType : ((p.Methods[num5].Def.ParameterCount > 0) ? meta.Parameters[p.Methods[num5].Def.ParameterStart + p.Methods[num5].Def.ParameterCount - 1].TypeIndex : p.Methods[num5].Def.ReturnType));
					list.Add(new ExplorerNode
					{
						Kind = NodeKind.Property,
						Tag = new PropertyTag(num4, typeDef, num5),
						Title = meta.GetString(propertyDef.NameIndex) + " : " + p.TypeTable.Name(typeIndex)
					});
				}
			}
		}
		for (int num6 = 0; num6 < typeDef2.EventCount; num6++)
		{
			int num7 = typeDef2.EventStart + num6;
			if (num7 >= 0 && num7 < meta.Events.Length)
			{
				EventDef eventDef = meta.Events[num7];
				int num8 = ((eventDef.Add >= 0) ? (typeDef2.MethodStart + eventDef.Add) : ((eventDef.Remove >= 0) ? (typeDef2.MethodStart + eventDef.Remove) : (-1)));
				if (num8 >= 0)
				{
					list.Add(new ExplorerNode
					{
						Kind = NodeKind.Event,
						Tag = new EventTag(num7, typeDef, num8),
						Title = meta.GetString(eventDef.NameIndex) + " : " + p.TypeTable.Name(eventDef.TypeIndex)
					});
				}
			}
		}
		foreach (MethodInfo item2 in (from m in Enumerable.Range(typeDef2.MethodStart, typeDef2.MethodCount)
			where m >= 0 && m < p.Methods.Length && !ix.IsAccessor(m)
			select p.Methods[m] into m
			orderby (!m.IsConstructor) ? 1 : 0
			select m).ThenBy<MethodInfo, string>((MethodInfo m) => m.Name, Ci).ThenBy((MethodInfo m) => m.Def.ParameterCount))
		{
			list.Add(new ExplorerNode
			{
				Kind = (item2.IsConstructor ? NodeKind.Constructor : NodeKind.Method),
				Tag = new MethodTag(item2.Index),
				Title = ix.MethodSignature(item2, withReturn: false) + (item2.IsConstructor ? "" : (" : " + p.TypeTable.Name(item2.Def.ReturnType))),
				Detail = ((item2.Address != 0L) ? item2.Address.ToString("X8") : null)
			});
		}
		return list;
	}

	public static IReadOnlyList<ExplorerNode> Functions(BinaryImage image)
	{
		Il2CppProgram p = image.Il2Cpp;
		List<Function> managed = new List<Function>();
		List<Function> generic = new List<Function>();
		List<Function> named = new List<Function>();
		List<Function> unnamed = new List<Function>();
		List<Function> plt = new List<Function>();
		foreach (Function function in image.Functions)
		{
			if (function.Il2CppMethod >= 0)
			{
				managed.Add(function);
			}
			else if (function.Il2CppGeneric >= 0)
			{
				generic.Add(function);
			}
			else if (function.IsPlt)
			{
				plt.Add(function);
			}
			else if (function.Name.StartsWith("sub_", StringComparison.Ordinal) && function.UserName == null)
			{
				unnamed.Add(function);
			}
			else
			{
				named.Add(function);
			}
		}
		List<ExplorerNode> list = new List<ExplorerNode>();
		if (p != null && managed.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Managed methods", managed.Count, expanded: true, () => ManagedByAssembly(p, managed)));
		}
		if (p != null && generic.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Generic instantiations", generic.Count, expanded: false, () => GenericByType(p, generic)));
		}
		if (named.Count > 0)
		{
			list.Add(Group(NodeKind.Group, (p == null) ? "Named functions" : "Runtime & exported functions", named.Count, p == null, () => ByNamespaceOrLetter(named)));
		}
		if (unnamed.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Unnamed (sub_)", unnamed.Count, expanded: false, () => AddressPages(unnamed)));
		}
		if (plt.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Imports (PLT stubs)", plt.Count, expanded: false, () => plt.Select(FunctionLeaf).ToList()));
		}
		return list;
	}

	private static ExplorerNode Group(NodeKind kind, string title, int count, bool expanded, Func<IReadOnlyList<ExplorerNode>> loader)
	{
		return new ExplorerNode
		{
			Kind = kind,
			Title = title,
			Count = count,
			Detail = count.ToString("N0", CultureInfo.InvariantCulture),
			Expanded = expanded,
			Loader = loader
		};
	}

	public static ExplorerNode FunctionLeaf(Function f)
	{
		return new ExplorerNode
		{
			Kind = (f.IsPlt ? NodeKind.PltStub : NodeKind.Function),
			Title = f.DisplayName,
			Detail = f.Addr.ToString("X8"),
			Tag = f
		};
	}

	private static ExplorerNode ManagedLeaf(Il2CppProgram p, Function f)
	{
		MethodInfo methodInfo = p.Methods[f.Il2CppMethod];
		return new ExplorerNode
		{
			Kind = (methodInfo.IsConstructor ? NodeKind.Constructor : NodeKind.Method),
			Title = p.Index.MethodSignature(methodInfo, withReturn: false),
			Detail = f.Addr.ToString("X8"),
			Tag = f
		};
	}

	private static IReadOnlyList<ExplorerNode> ManagedByAssembly(Il2CppProgram p, List<Function> managed)
	{
		return (from x in (from f in managed
				group f by p.Types[p.Methods[f.Il2CppMethod].TypeIndex].ImageIndex into g
				select (Image: (g.Key >= 0) ? p.Images[g.Key] : null, Items: g.ToList()) into x
				orderby (x.Image != null) ? AssemblyPriority(x.Image.Name) : 9
				select x).ThenBy(x => x.Image?.Name, Ci)
			select Group(NodeKind.Assembly, x.Image?.ShortName ?? "(unknown)", x.Items.Count, x.Image != null && AssemblyPriority(x.Image.Name) == 0, () => ManagedByNamespace(p, x.Items))).ToList();
	}

	private static IReadOnlyList<ExplorerNode> ManagedByNamespace(Il2CppProgram p, List<Function> items)
	{
		List<ExplorerNode> list = new List<ExplorerNode>();
		foreach (IGrouping<string, Function> item in (from f in items
			group f by p.Types[p.Methods[f.Il2CppMethod].TypeIndex].Namespace).OrderBy<IGrouping<string, Function>, string>((IGrouping<string, Function> g) => g.Key, Ci))
		{
			List<Function> list2 = item.ToList();
			if (item.Key.Length == 0)
			{
				list.AddRange(ManagedByType(p, list2));
				continue;
			}
			list.Add(Group(NodeKind.Namespace, item.Key, list2.Count, expanded: false, () => ManagedByType(p, list2)));
		}
		return list;
	}

	private static IReadOnlyList<ExplorerNode> ManagedByType(Il2CppProgram p, List<Function> items)
	{
		return (from f in items
			group f by p.Methods[f.Il2CppMethod].TypeIndex).OrderBy<IGrouping<int, Function>, string>((IGrouping<int, Function> g) => p.Types[g.Key].Name, Ci).Select(delegate(IGrouping<int, Function> g)
		{
			List<Function> list = g.OrderBy((Function f) => f.Addr).ToList();
			return new ExplorerNode
			{
				Kind = KindFor(p.Index.KindOf(g.Key)),
				Count = list.Count,
				Detail = list.Count.ToString("N0", CultureInfo.InvariantCulture),
				Title = p.TypeTable.DefinitionName(g.Key, full: false, withGenericParams: true),
				Tag = new TypeTag(g.Key),
				Loader = () => list.Select((Function f) => ManagedLeaf(p, f)).ToList()
			};
		}).ToList();
	}

	private static IReadOnlyList<ExplorerNode> GenericByType(Il2CppProgram p, List<Function> items)
	{
		return (from f in items
			group f by p.Methods[p.GenericMethods[f.Il2CppGeneric].MethodDefIndex].TypeIndex).OrderBy<IGrouping<int, Function>, string>((IGrouping<int, Function> g) => p.TypeFullName(g.Key), Ci).Select(delegate(IGrouping<int, Function> g)
		{
			List<Function> list = g.OrderBy<Function, string>((Function f) => f.DisplayName, Ci).ToList();
			return new ExplorerNode
			{
				Kind = KindFor(p.Index.KindOf(g.Key)),
				Count = list.Count,
				Detail = list.Count.ToString("N0", CultureInfo.InvariantCulture),
				Title = p.TypeFullName(g.Key),
				Tag = new TypeTag(g.Key),
				Loader = () => PagedLeaves(list.Select(FunctionLeaf).ToList())
			};
		}).ToList();
	}

	private static string TypeFullName(this Il2CppProgram p, int typeDef)
	{
		return p.Index.TypeFullName(typeDef);
	}

	private static IReadOnlyList<ExplorerNode> ByNamespaceOrLetter(List<Function> items)
	{
		return items.GroupBy(KeyOf).OrderBy<IGrouping<string, Function>, string>((IGrouping<string, Function> g) => g.Key, Ci).Select(delegate(IGrouping<string, Function> g)
		{
			List<Function> list = g.OrderBy<Function, string>((Function f) => f.DisplayName, Ci).ToList();
			return Group(NodeKind.Namespace, g.Key, list.Count, expanded: false, () => PagedLeaves(list.Select(FunctionLeaf).ToList()));
		})
			.ToList();
		static string KeyOf(Function f)
		{
			string displayName = f.DisplayName;
			int num = displayName.IndexOf("::", StringComparison.Ordinal);
			if (num > 0 && !displayName.StartsWith('<'))
			{
				return displayName.Substring(0, num);
			}
			if (displayName.StartsWith("il2cpp_", StringComparison.Ordinal))
			{
				return "il2cpp API";
			}
			if (displayName.Length <= 0)
			{
				return "?";
			}
			return char.ToUpperInvariant(displayName[0]).ToString();
		}
	}

	private static IReadOnlyList<ExplorerNode> AddressPages(List<Function> items)
	{
		List<Function> list = items.OrderBy((Function f) => f.Addr).ToList();
		List<ExplorerNode> list2 = new List<ExplorerNode>();
		for (int num = 0; num < list.Count; num += 1000)
		{
			List<Function> slice = list.GetRange(num, Math.Min(1000, list.Count - num));
			list2.Add(new ExplorerNode
			{
				Kind = NodeKind.Page,
				Title = $"{slice[0].Addr:X8} - {slice[^1].Addr:X8}",
				Count = slice.Count,
				Detail = slice.Count.ToString("N0", CultureInfo.InvariantCulture),
				Loader = () => slice.Select(FunctionLeaf).ToList()
			});
		}
		return list2;
	}

	public static IReadOnlyList<ExplorerNode> PagedLeaves(IReadOnlyList<ExplorerNode> leaves)
	{
		if (leaves.Count <= 1000)
		{
			return leaves;
		}
		List<ExplorerNode> list = new List<ExplorerNode>();
		for (int i = 0; i < leaves.Count; i += 1000)
		{
			int count = Math.Min(1000, leaves.Count - i);
			List<ExplorerNode> slice = leaves.Skip(i).Take(count).ToList();
			list.Add(new ExplorerNode
			{
				Kind = NodeKind.Page,
				Title = Trim(slice[0].Title) + " ... " + Trim(slice[^1].Title),
				Count = count,
				Detail = count.ToString("N0", CultureInfo.InvariantCulture),
				Loader = () => slice
			});
		}
		return list;
	}

	private static string Trim(string s)
	{
		if (s.Length > 28)
		{
			return s.Substring(0, 28) + "…";
		}
		return s;
	}

	public static IReadOnlyList<ExplorerNode> Strings(BinaryImage image)
	{
		List<ExplorerNode> list = new List<ExplorerNode>();
		Il2CppProgram p = image.Il2Cpp;
		if (p != null && p.Meta.StringLiterals.Length != 0)
		{
			int n = p.Meta.StringLiterals.Length;
			list.Add(Group(NodeKind.Group, "Managed string literals", n, expanded: true, () => Pages(n, (int i) => new ExplorerNode
			{
				Kind = NodeKind.Literal,
				Title = Preview(p.Meta.GetStringLiteral(i)),
				Tag = new LiteralTag(i)
			})));
		}
		if (image.Strings.Count > 0)
		{
			List<DetectedString> strings = image.Strings;
			list.Add(Group(NodeKind.Group, "Binary strings", strings.Count, p == null, () => Pages(strings.Count, (int i) => StringLeaf(strings[i]))));
		}
		return list;
	}

	public static ExplorerNode StringLeaf(DetectedString s)
	{
		return new ExplorerNode
		{
			Kind = NodeKind.String,
			Title = Preview(s.Text),
			Detail = s.Addr.ToString("X8"),
			Tag = s
		};
	}

	private static string SecretText(Il2CppProgram? p, SecretFinding f)
	{
		object tag = f.Tag;
		if (!(tag is LiteralTag literalTag))
		{
			if (tag is DetectedString detectedString)
			{
				return detectedString.Text;
			}
		}
		else if (p != null)
		{
			return p.Meta.GetStringLiteral(literalTag.Index);
		}
		return "";
	}

	private static ExplorerNode SecretLeaf(Il2CppProgram? p, SecretFinding f)
	{
		return new ExplorerNode
		{
			Kind = NodeKind.Secret,
			Title = f.Category,
			Detail = Preview(SecretText(p, f), 80),
			Tag = f.Tag
		};
	}

	public static IReadOnlyList<ExplorerNode> Secrets(BinaryImage image, IReadOnlyList<SecretFinding> findings)
	{
		Il2CppProgram p = image.Il2Cpp;
		List<SecretFinding> high = findings.Where((SecretFinding f) => f.Severity == SecretSeverity.High).ToList();
		List<SecretFinding> medium = findings.Where((SecretFinding f) => f.Severity == SecretSeverity.Medium).ToList();
		List<ExplorerNode> list = new List<ExplorerNode>();
		if (high.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Likely secrets", high.Count, expanded: true, () => high.Select((SecretFinding f) => SecretLeaf(p, f)).ToList()));
		}
		if (medium.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Worth a look", medium.Count, high.Count == 0, () => medium.Select((SecretFinding f) => SecretLeaf(p, f)).ToList()));
		}
		return list;
	}

	public static IReadOnlyList<ExplorerNode> SearchSecrets(BinaryImage image, IReadOnlyList<SecretFinding> findings, string query)
	{
		query = query.Trim();
		if (query.Length == 0)
		{
			return Array.Empty<ExplorerNode>();
		}
		Il2CppProgram p = image.Il2Cpp;
		return (from f in findings
			where f.Category.Contains(query, StringComparison.OrdinalIgnoreCase) || SecretText(p, f).Contains(query, StringComparison.OrdinalIgnoreCase)
			select SecretLeaf(p, f)).ToList();
	}

	private static IReadOnlyList<ExplorerNode> Pages(int total, Func<int, ExplorerNode> make)
	{
		if (total <= 1000)
		{
			return Enumerable.Range(0, total).Select(make).ToList();
		}
		List<ExplorerNode> list = new List<ExplorerNode>();
		for (int i = 0; i < total; i += 1000)
		{
			int start = i;
			int n = Math.Min(1000, total - i);
			list.Add(new ExplorerNode
			{
				Kind = NodeKind.Page,
				Title = $"{start:N0} - {start + n - 1:N0}",
				Count = n,
				Detail = n.ToString("N0", CultureInfo.InvariantCulture),
				Loader = () => Enumerable.Range(start, n).Select(make).ToList()
			});
		}
		return list;
	}

	public static string Preview(string text, int max = 100)
	{
		string text2 = text.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r")
			.Replace("\n", "\\n");
		if (text2.Length > max)
		{
			return text2.Substring(0, max) + "…";
		}
		return text2;
	}

	public static IReadOnlyList<ExplorerNode> Binary(BinaryImage image, IReadOnlyList<Bookmark>? bookmarks = null)
	{
		List<ExplorerNode> list = new List<ExplorerNode>();
		List<Section> sections = image.Sections.Where((Section s) => s.Name.Length > 0).ToList();
		list.Add(Group(NodeKind.Group, "Sections", sections.Count, expanded: true, () => sections.Select((Section s) => new ExplorerNode
		{
			Kind = NodeKind.Section,
			Title = s.Name,
			Tag = s,
			Detail = $"{s.Addr:X8}  {s.Size:X}  {s.Flags}"
		}).ToList()));
		list.Add(Group(NodeKind.Group, "Segments", image.Segments.Count, expanded: false, () => image.Segments.Select((Segment s) => new ExplorerNode
		{
			Kind = NodeKind.Segment,
			Title = s.Type,
			Tag = s,
			Detail = $"{s.Addr:X8}  {s.MemSize:X}  {s.Flags}"
		}).ToList()));
		list.Add(Group(NodeKind.Group, "Imports", image.Imports.Count, expanded: false, () => PagedLeaves(image.Imports.Select((Symbol s) => new ExplorerNode
		{
			Kind = NodeKind.Import,
			Title = s.DisplayName,
			Tag = s,
			Detail = s.Library
		}).ToList())));
		list.Add(Group(NodeKind.Group, "Exports", image.Exports.Count, expanded: false, () => PagedLeaves(image.Exports.Select((Symbol s) => new ExplorerNode
		{
			Kind = NodeKind.Export,
			Title = s.DisplayName,
			Tag = s,
			Detail = s.Addr.ToString("X8")
		}).ToList())));
		if (image.Libraries.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Libraries", image.Libraries.Count, expanded: false, () => image.Libraries.Select((string l) => new ExplorerNode
			{
				Kind = NodeKind.Library,
				Title = l
			}).ToList()));
		}
		List<DetectedString> sigs = JniDetector.SignatureStrings(image);
		if (image.JniEntries.Count > 0 || sigs.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "JNI", image.JniEntries.Count + sigs.Count, expanded: false, () => image.JniEntries.Select((JniEntry e) => new ExplorerNode
			{
				Kind = NodeKind.Jni,
				Title = e.Description,
				Tag = e,
				Detail = e.Addr.ToString("X8")
			}).Concat(sigs.Select((DetectedString s) => new ExplorerNode
			{
				Kind = NodeKind.String,
				Title = "sig: " + s.Text,
				Tag = s,
				Detail = s.Addr.ToString("X8")
			})).ToList()));
		}
		if (bookmarks != null && bookmarks.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Bookmarks", bookmarks.Count, expanded: true, () => bookmarks.Select((Bookmark b) => new ExplorerNode
			{
				Kind = NodeKind.Bookmark,
				Title = b.Label,
				Tag = b,
				Detail = b.Addr.ToString("X8")
			}).ToList()));
		}
		if (image.Patches.Count > 0)
		{
			list.Add(Group(NodeKind.Group, "Patches", image.Patches.Count, expanded: true, () => image.Patches.Select((Patch pt) => new ExplorerNode
			{
				Kind = NodeKind.Patch,
				Title = $"{pt.Replacement.Length} byte(s) at file offset 0x{pt.Offset:X}",
				Tag = pt,
				Detail = image.OffsetToVaddr((ulong)pt.Offset).GetValueOrDefault().ToString("X8")
			}).ToList()));
		}
		return list;
	}

	public static IReadOnlyList<ExplorerNode> SearchTypes(Il2CppProgram p, string query, int limit = 500)
	{
		List<ExplorerNode> list = new List<ExplorerNode>();
		query = query.Trim();
		if (query.Length == 0)
		{
			return list;
		}
		ProgramIndex index = p.Index;
		Il2CppMetadata meta = p.Meta;
		for (int i = 0; i < p.Types.Length; i++)
		{
			if (list.Count >= limit)
			{
				break;
			}
			if (index.TypeFullName(i).Contains(query, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(new ExplorerNode
				{
					Kind = KindFor(index.KindOf(i)),
					Title = index.TypeFullName(i),
					Tag = new TypeTag(i),
					Detail = p.Images.ElementAtOrDefault(p.Types[i].ImageIndex)?.ShortName
				});
			}
		}
		int num = limit * 2;
		for (int j = 0; j < p.Methods.Length; j++)
		{
			if (list.Count >= num)
			{
				break;
			}
			MethodInfo methodInfo = p.Methods[j];
			if ((methodInfo.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || (query.Contains('.') && (index.TypeFullName(methodInfo.TypeIndex) + "." + methodInfo.Name).Contains(query, StringComparison.OrdinalIgnoreCase))) && (!index.IsAccessor(j) || methodInfo.Name.Contains(query, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(new ExplorerNode
				{
					Kind = (methodInfo.IsConstructor ? NodeKind.Constructor : NodeKind.Method),
					Tag = new MethodTag(j),
					Title = index.TypeFullName(methodInfo.TypeIndex) + "." + index.MethodSignature(methodInfo, withReturn: false),
					Detail = ((methodInfo.Address != 0L) ? methodInfo.Address.ToString("X8") : null)
				});
			}
		}
		num = limit * 3;
		for (int k = 0; k < meta.Fields.Length; k++)
		{
			if (list.Count >= num)
			{
				break;
			}
			if (meta.GetString(meta.Fields[k].NameIndex).Contains(query, StringComparison.OrdinalIgnoreCase))
			{
				int num2 = index.FieldOwner(k);
				if (num2 >= 0)
				{
					list.Add(new ExplorerNode
					{
						Kind = NodeKind.Field,
						Tag = new FieldTag(k),
						Title = index.TypeFullName(num2) + "." + p.FieldDisplayName(k)
					});
				}
			}
		}
		return list;
	}

	public static IReadOnlyList<ExplorerNode> SearchFunctions(BinaryImage image, string query, int limit = 1000)
	{
		query = query.Trim();
		List<ExplorerNode> list = new List<ExplorerNode>();
		if (query.Length == 0)
		{
			return list;
		}
		foreach (Function function in image.Functions)
		{
			if (function.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) || function.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || function.Addr.ToString("X8").Contains(query, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(FunctionLeaf(function));
				if (list.Count >= limit)
				{
					break;
				}
			}
		}
		return list;
	}

	public static IReadOnlyList<ExplorerNode> SearchStrings(BinaryImage image, string query, int limit = 1000)
	{
		query = query.Trim();
		List<ExplorerNode> list = new List<ExplorerNode>();
		if (query.Length == 0)
		{
			return list;
		}
		Il2CppProgram il2Cpp = image.Il2Cpp;
		if (il2Cpp != null)
		{
			for (int i = 0; i < il2Cpp.Meta.StringLiterals.Length; i++)
			{
				if (list.Count >= limit / 2)
				{
					break;
				}
				string stringLiteral = il2Cpp.Meta.GetStringLiteral(i);
				if (stringLiteral.Contains(query, StringComparison.OrdinalIgnoreCase))
				{
					list.Add(new ExplorerNode
					{
						Kind = NodeKind.Literal,
						Title = Preview(stringLiteral),
						Tag = new LiteralTag(i)
					});
				}
			}
		}
		foreach (DetectedString @string in image.Strings)
		{
			if (list.Count >= limit)
			{
				break;
			}
			if (@string.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(StringLeaf(@string));
			}
		}
		return list;
	}
}
