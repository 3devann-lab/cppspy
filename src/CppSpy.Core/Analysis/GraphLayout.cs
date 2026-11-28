using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Analysis;

public static class GraphLayout
{
	public static GraphLayoutResult Compute(IReadOnlyList<BasicBlock> blocks, Func<BasicBlock, (double Width, double Height)> measure, double hGap = 36.0, double vGap = 48.0)
	{
		if (blocks.Count == 0)
		{
			return new GraphLayoutResult(Array.Empty<LayoutNode>(), Array.Empty<LayoutEdge>(), 0.0, 0.0);
		}
		int count = blocks.Count;
		Dictionary<ulong, int> dictionary = new Dictionary<ulong, int>();
		for (int i = 0; i < count; i++)
		{
			dictionary[blocks[i].Start] = i;
		}
		List<(int To, EdgeKind Kind)>[] succ = new List<(int, EdgeKind)>[count];
		for (int j = 0; j < count; j++)
		{
			succ[j] = new List<(int, EdgeKind)>();
			foreach (BlockEdge edge in blocks[j].Edges)
			{
				if (dictionary.TryGetValue(edge.Target, out var value))
				{
					succ[j].Add((value, edge.Kind));
				}
			}
		}
		int[] array = new int[count];
		HashSet<(int, int)> back = new HashSet<(int, int)>();
		List<int> list = new List<int>();
		List<int> list2 = new List<int>();
		for (int k = 0; k < count; k++)
		{
			if (array[k] != 0)
			{
				continue;
			}
			Stack<(int, int)> stack = new Stack<(int, int)>();
			stack.Push((k, 0));
			array[k] = 1;
			list.Add(k);
			while (stack.Count > 0)
			{
				var (num, num2) = stack.Pop();
				if (num2 < succ[num].Count)
				{
					stack.Push((num, num2 + 1));
					int item = succ[num][num2].To;
					if (array[item] == 0)
					{
						array[item] = 1;
						list.Add(item);
						stack.Push((item, 0));
					}
					else if (array[item] == 1)
					{
						back.Add((num, item));
					}
				}
				else
				{
					array[num] = 2;
					list2.Add(num);
				}
			}
		}
		int[] layer = new int[count];
		for (int num3 = list2.Count - 1; num3 >= 0; num3--)
		{
			int num4 = list2[num3];
			foreach (var item6 in succ[num4])
			{
				int item2 = item6.To;
				if (!back.Contains((num4, item2)) && num4 != item2)
				{
					layer[item2] = Math.Max(layer[item2], layer[num4] + 1);
				}
			}
		}
		int num5 = layer.Max() + 1;
		int[] array2 = new int[count];
		for (int l = 0; l < list.Count; l++)
		{
			array2[list[l]] = l;
		}
		List<int>[] rows = (from _ in Enumerable.Range(0, num5)
			select new List<int>()).ToArray();
		foreach (int item7 in list)
		{
			rows[layer[item7]].Add(item7);
		}
		List<int>[] preds = new List<int>[count];
		for (int num6 = 0; num6 < count; num6++)
		{
			preds[num6] = new List<int>();
		}
		for (int num7 = 0; num7 < count; num7++)
		{
			foreach (var item8 in succ[num7])
			{
				int item3 = item8.To;
				if (!back.Contains((num7, item3)) && num7 != item3)
				{
					preds[item3].Add(num7);
				}
			}
		}
		double[] pos = new double[count];
		Reindex();
		for (int num8 = 0; num8 < 4; num8++)
		{
			for (int num9 = 1; num9 < num5; num9++)
			{
				SortBy(rows[num9], (int v) => preds[v], pos, array2);
			}
			Reindex();
			for (int num10 = num5 - 2; num10 >= 0; num10--)
			{
				SortBy(rows[num10], (int v) => (from s in succ[v]
					where layer[s.To] > layer[v] && !back.Contains((v, s.To))
					select s.To).ToList(), pos, array2);
			}
			Reindex();
		}
		(double Width, double Height)[] size = blocks.Select(measure).ToArray();
		double[] array3 = rows.Select((List<int> r) => r.Sum((int v) => size[v].Width) + hGap * (double)Math.Max(r.Count - 1, 0)).ToArray();
		double[] array4 = rows.Select((List<int> r) => (r.Count != 0) ? r.Max((int v) => size[v].Height) : 0.0).ToArray();
		double num11 = array3.Max();
		LayoutNode[] array5 = new LayoutNode[count];
		double num12 = 0.0;
		for (int num13 = 0; num13 < num5; num13++)
		{
			double num14 = (num11 - array3[num13]) / 2.0;
			foreach (int item9 in rows[num13])
			{
				array5[item9] = new LayoutNode(blocks[item9].Start, num14, num12, size[item9].Width, size[item9].Height, num13);
				num14 += size[item9].Width + hGap;
			}
			num12 += array4[num13] + vGap;
		}
		List<LayoutEdge> list3 = new List<LayoutEdge>();
		int num15 = 0;
		for (int num16 = 0; num16 < count; num16++)
		{
			foreach (var item10 in succ[num16])
			{
				int item4 = item10.To;
				EdgeKind item5 = item10.Kind;
				bool flag = back.Contains((num16, item4)) || num16 == item4;
				bool flag2 = flag || layer[item4] - layer[num16] > 1;
				list3.Add(new LayoutEdge(blocks[num16].Start, blocks[item4].Start, item5, flag, flag2 ? num15++ : (-1)));
			}
		}
		return new GraphLayoutResult(array5, list3, num11, Math.Max(num12 - vGap, 0.0));
		void Reindex()
		{
			List<int>[] array6 = rows;
			foreach (List<int> list4 in array6)
			{
				for (int n = 0; n < list4.Count; n++)
				{
					pos[list4[n]] = n;
				}
			}
		}
	}

	private static void SortBy(List<int> row, Func<int, List<int>> neighbours, double[] pos, int[] discovery)
	{
		Dictionary<int, double> key = row.ToDictionary((int v) => v, delegate(int v)
		{
			List<int> list = neighbours(v);
			return (list.Count != 0) ? list.Average((int u) => pos[u]) : pos[v];
		});
		row.Sort(delegate(int a, int b)
		{
			int num = key[a].CompareTo(key[b]);
			return (num == 0) ? discovery[a].CompareTo(discovery[b]) : num;
		});
	}
}
