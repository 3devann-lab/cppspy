using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed class Cfg
{
	private readonly IrFunction _fn;

	public List<Block> Rpo { get; } = new List<Block>();

	public Dictionary<Block, List<Block>> DomChildren { get; } = new Dictionary<Block, List<Block>>();

	public Dictionary<Block, HashSet<Block>> Frontier { get; } = new Dictionary<Block, HashSet<Block>>();

	public List<(Block Tail, Block Header)> BackEdges { get; } = new List<(Block, Block)>();

	public Cfg(IrFunction fn)
	{
		_fn = fn;
		Recompute();
	}

	public void Recompute()
	{
		foreach (Block block5 in _fn.Blocks)
		{
			block5.Preds.Clear();
			block5.Succs.Clear();
			block5.IDom = null;
			block5.Rpo = -1;
		}
		foreach (Block block6 in _fn.Blocks)
		{
			foreach (Block item in SuccessorsOf(block6))
			{
				if (!block6.Succs.Contains(item))
				{
					block6.Succs.Add(item);
				}
				if (!item.Preds.Contains(block6))
				{
					item.Preds.Add(block6);
				}
			}
		}
		Rpo.Clear();
		HashSet<Block> hashSet = new HashSet<Block>();
		List<Block> list = new List<Block>();
		Stack<(Block, int)> stack = new Stack<(Block, int)>();
		stack.Push((_fn.Entry, 0));
		hashSet.Add(_fn.Entry);
		while (stack.Count > 0)
		{
			var (block, num) = stack.Pop();
			if (num < block.Succs.Count)
			{
				stack.Push((block, num + 1));
				Block block2 = block.Succs[num];
				if (hashSet.Add(block2))
				{
					stack.Push((block2, 0));
				}
			}
			else
			{
				list.Add(block);
			}
		}
		for (int num2 = list.Count - 1; num2 >= 0; num2--)
		{
			Rpo.Add(list[num2]);
		}
		for (int i = 0; i < Rpo.Count; i++)
		{
			Rpo[i].Rpo = i;
		}
		_fn.Entry.IDom = _fn.Entry;
		bool flag = true;
		while (flag)
		{
			flag = false;
			foreach (Block item2 in Rpo)
			{
				if (item2 == _fn.Entry)
				{
					continue;
				}
				Block block3 = null;
				foreach (Block pred in item2.Preds)
				{
					if (pred.IDom != null && pred.Rpo >= 0)
					{
						block3 = ((block3 == null) ? pred : Intersect(pred, block3));
					}
				}
				if (block3 != null && item2.IDom != block3)
				{
					item2.IDom = block3;
					flag = true;
				}
			}
		}
		DomChildren.Clear();
		foreach (Block item3 in Rpo)
		{
			DomChildren[item3] = new List<Block>();
		}
		foreach (Block item4 in Rpo)
		{
			if (item4 != _fn.Entry)
			{
				Block iDom = item4.IDom;
				if (iDom != null)
				{
					DomChildren[iDom].Add(item4);
				}
			}
		}
		Frontier.Clear();
		foreach (Block item5 in Rpo)
		{
			Frontier[item5] = new HashSet<Block>();
		}
		foreach (Block item6 in Rpo)
		{
			if (item6.Preds.Count < 2)
			{
				continue;
			}
			foreach (Block pred2 in item6.Preds)
			{
				if (pred2.Rpo < 0)
				{
					continue;
				}
				Block block4 = pred2;
				while (block4 != item6.IDom && block4 != null)
				{
					Frontier[block4].Add(item6);
					if (block4 == _fn.Entry)
					{
						break;
					}
					block4 = block4.IDom;
				}
			}
		}
		BackEdges.Clear();
		foreach (Block item7 in Rpo)
		{
			foreach (Block succ in item7.Succs)
			{
				if (Dominates(succ, item7))
				{
					BackEdges.Add((item7, succ));
				}
			}
		}
	}

	public static IEnumerable<Block> SuccessorsOf(Block b)
	{
		Terminator term = b.Term;
		if (!(term is Jump jump))
		{
			if (!(term is CondJump condJump))
			{
				if (term is SwitchJump switchJump)
				{
					return switchJump.Cases.Append(switchJump.Default).Distinct();
				}
				return Array.Empty<Block>();
			}
			return (condJump.IfTrue != condJump.IfFalse) ? new Block[2] { condJump.IfTrue, condJump.IfFalse } : new Block[1] { condJump.IfTrue };
		}
		return new Block[1] { jump.Target };
	}

	private static Block Intersect(Block a, Block b)
	{
		while (a != b)
		{
			while (a.Rpo > b.Rpo)
			{
				a = a.IDom;
			}
			while (b.Rpo > a.Rpo)
			{
				b = b.IDom;
			}
		}
		return a;
	}

	public bool Dominates(Block a, Block b)
	{
		Block block = b;
		while (true)
		{
			if (block == a)
			{
				return true;
			}
			if (block == _fn.Entry || block.IDom == null || block.IDom == block)
			{
				break;
			}
			block = block.IDom;
		}
		return false;
	}

	public HashSet<Block> LoopBody(Block tail, Block header)
	{
		HashSet<Block> hashSet = new HashSet<Block> { header };
		Stack<Block> stack = new Stack<Block>();
		if (hashSet.Add(tail))
		{
			stack.Push(tail);
		}
		while (stack.Count > 0)
		{
			foreach (Block pred in stack.Pop().Preds)
			{
				if (pred.Rpo >= 0 && hashSet.Add(pred))
				{
					stack.Push(pred);
				}
			}
		}
		return hashSet;
	}

	public Dictionary<Block, HashSet<Block>> Loops()
	{
		Dictionary<Block, HashSet<Block>> dictionary = new Dictionary<Block, HashSet<Block>>();
		foreach (var backEdge in BackEdges)
		{
			Block item = backEdge.Tail;
			Block item2 = backEdge.Header;
			HashSet<Block> hashSet = LoopBody(item, item2);
			if (dictionary.TryGetValue(item2, out var value))
			{
				value.UnionWith(hashSet);
			}
			else
			{
				dictionary[item2] = hashSet;
			}
		}
		return dictionary;
	}

	public Dictionary<Block, Block?> PostDominators()
	{
		List<Block> list = Rpo.Where((Block b) => b.Succs.Count == 0).ToList();
		List<Block> list2 = new List<Block>();
		HashSet<Block> hashSet = new HashSet<Block>();
		Stack<(Block, int)> stack = new Stack<(Block, int)>();
		List<Block> list3 = new List<Block>();
		foreach (Block item in list)
		{
			if (!hashSet.Add(item))
			{
				continue;
			}
			stack.Push((item, 0));
			while (stack.Count > 0)
			{
				var (block, num) = stack.Pop();
				if (num < block.Preds.Count)
				{
					stack.Push((block, num + 1));
					Block block2 = block.Preds[num];
					if (block2.Rpo >= 0 && hashSet.Add(block2))
					{
						stack.Push((block2, 0));
					}
				}
				else
				{
					list3.Add(block);
				}
			}
		}
		for (int num2 = list3.Count - 1; num2 >= 0; num2--)
		{
			list2.Add(list3[num2]);
		}
		Dictionary<Block, int> dictionary = new Dictionary<Block, int>();
		for (int num3 = 0; num3 < list2.Count; num3++)
		{
			dictionary[list2[num3]] = num3;
		}
		Dictionary<Block, Block> dictionary2 = new Dictionary<Block, Block>();
		foreach (Block item2 in list)
		{
			dictionary2[item2] = null;
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			foreach (Block item3 in list2)
			{
				if (list.Contains(item3))
				{
					continue;
				}
				Block block3 = null;
				bool flag2 = true;
				foreach (Block succ in item3.Succs)
				{
					if (dictionary2.ContainsKey(succ) || list.Contains(succ))
					{
						if (flag2)
						{
							block3 = succ;
							flag2 = false;
						}
						else
						{
							block3 = IntersectPost(block3, succ, dictionary2, dictionary);
						}
					}
				}
				if (!flag2 && (!dictionary2.TryGetValue(item3, out var value) || value != block3))
				{
					dictionary2[item3] = block3;
					flag = true;
				}
			}
		}
		return dictionary2;
	}

	private static Block? IntersectPost(Block? a, Block? b, Dictionary<Block, Block?> ipdom, Dictionary<Block, int> number)
	{
		while (a != b)
		{
			if (a == null || b == null)
			{
				return null;
			}
			while (a != null && b != null && number[a] > number[b])
			{
				a = ipdom.GetValueOrDefault(a);
			}
			while (a != null && b != null && number[b] > number[a])
			{
				b = ipdom.GetValueOrDefault(b);
			}
			if (a == null || b == null)
			{
				return null;
			}
		}
		return a;
	}
}
