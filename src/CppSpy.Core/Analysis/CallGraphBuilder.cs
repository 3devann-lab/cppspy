using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CppSpy.Core.Analysis;

public static class CallGraphBuilder
{
	public static CallGraphResult Build(BinaryImage image, Function root, int depth = 2, int maxNodes = 300)
	{
		Dictionary<ulong, CallGraphNode> dictionary = new Dictionary<ulong, CallGraphNode> { [root.Addr] = new CallGraphNode(root.Addr, root.DisplayName, 0) };
		HashSet<CallGraphEdge> hashSet = new HashSet<CallGraphEdge>();
		Expand(image, new ulong[1] { root.Addr }, depth, maxNodes, dictionary, hashSet, forward: true);
		Expand(image, new ulong[1] { root.Addr }, depth, maxNodes, dictionary, hashSet, forward: false);
		return new CallGraphResult((from n in dictionary.Values
			orderby n.Depth, n.Addr
			select n).ToList(), hashSet.ToList());
	}

	private static void Expand(BinaryImage image, IReadOnlyList<ulong> frontier, int depth, int maxNodes, Dictionary<ulong, CallGraphNode> nodes, HashSet<CallGraphEdge> edges, bool forward)
	{
		for (int i = 1; i <= depth; i++)
		{
			if (nodes.Count >= maxNodes)
			{
				break;
			}
			List<ulong> list = new List<ulong>();
			foreach (ulong item in frontier)
			{
				foreach (ulong item2 in forward ? Callees(image, item) : Callers(image, item))
				{
					edges.Add(forward ? new CallGraphEdge(item, item2) : new CallGraphEdge(item2, item));
					if (!nodes.ContainsKey(item2) && nodes.Count < maxNodes)
					{
						string name = image.FunctionAt(item2)?.DisplayName ?? $"sub_{item2:X}";
						nodes[item2] = new CallGraphNode(item2, name, forward ? i : (-i));
						list.Add(item2);
					}
				}
			}
			frontier = list;
		}
	}

	private static IEnumerable<ulong> Callees(BinaryImage image, ulong addr)
	{
		Function function = image.FunctionAt(addr);
		if (function == null)
		{
			yield break;
		}
		HashSet<ulong> seen = new HashSet<ulong>();
		foreach (XRef item in image.XRefs.FromRange(function.Addr, function.End))
		{
			if (item.Kind == XRefKind.Call)
			{
				ulong num = image.FunctionAt(item.Dst)?.Addr ?? item.Dst;
				if (seen.Add(num))
				{
					yield return num;
				}
			}
		}
	}

	private static IEnumerable<ulong> Callers(BinaryImage image, ulong addr)
	{
		HashSet<ulong> seen = new HashSet<ulong>();
		foreach (XRef item in image.XRefs.To(addr))
		{
			if (item.Kind == XRefKind.Call)
			{
				ulong num = image.FunctionAt(item.Src)?.Addr ?? item.Src;
				if (seen.Add(num))
				{
					yield return num;
				}
			}
		}
	}

	public static string ToDot(CallGraphResult g, ulong root)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("digraph CallGraph {");
		stringBuilder.AppendLine("  rankdir=LR; node [shape=box, fontname=\"Consolas\", fontsize=10];");
		foreach (CallGraphNode node in g.Nodes)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(15, 3, stringBuilder2);
			handler.AppendLiteral("  n");
			handler.AppendFormatted(node.Addr, "X");
			handler.AppendLiteral(" [label=\"");
			handler.AppendFormatted(Escape(node.Name));
			handler.AppendLiteral("\"");
			handler.AppendFormatted((node.Addr == root) ? ", style=filled, fillcolor=\"#ffd966\"" : "");
			handler.AppendLiteral("];");
			stringBuilder3.AppendLine(ref handler);
		}
		foreach (CallGraphEdge edge in g.Edges)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(9, 2, stringBuilder2);
			handler.AppendLiteral("  n");
			handler.AppendFormatted(edge.Caller, "X");
			handler.AppendLiteral(" -> n");
			handler.AppendFormatted(edge.Callee, "X");
			handler.AppendLiteral(";");
			stringBuilder4.AppendLine(ref handler);
		}
		stringBuilder.AppendLine("}");
		return stringBuilder.ToString();
	}

	private static string Escape(string s)
	{
		return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
	}
}
