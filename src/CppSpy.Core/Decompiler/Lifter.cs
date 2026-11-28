using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Decompiler;

public sealed class Lifter
{
	private readonly BinaryImage _image;

	private readonly ILiftContext _ctx;

	private IrFunction _fn;

	private ulong _start;

	private ulong _end;

	private uint[] _words = Array.Empty<uint>();

	private Dictionary<ulong, Block> _blockAt = new Dictionary<ulong, Block>();

	private Block _cur;

	private long _spOffset;

	private bool _spKnown;

	private long? _fpOffset;

	private Dictionary<Block, long> _entrySp = new Dictionary<Block, long>();

	private string? _failure;

	private int _tempCounter;

	private Var Flags => _fn.Arch(RegClass.Flags, 0);

	public Lifter(BinaryImage image, ILiftContext? ctx = null)
	{
		_image = image;
		_ctx = ctx ?? DefaultLiftContext.Instance;
	}

	private Var NewTemp()
	{
		return _fn.Arch(RegClass.Int, 100 + _tempCounter++);
	}

	public Result<IrFunction> Lift(ulong addr, ulong size)
	{
		if (size < 4)
		{
			return Result<IrFunction>.Fail("Function is empty.");
		}
		ReadOnlyMemory<byte>? readOnlyMemory = _image.ReadAt(addr, (int)Math.Min(size, 2147483647uL));
		if (readOnlyMemory.HasValue)
		{
			ReadOnlyMemory<byte> valueOrDefault = readOnlyMemory.GetValueOrDefault();
			int num = valueOrDefault.Length / 4;
			_words = new uint[num];
			for (int i = 0; i < num; i++)
			{
				_words[i] = BinaryPrimitives.ReadUInt32LittleEndian(valueOrDefault.Span.Slice(i * 4));
			}
			_start = addr;
			_end = addr + (ulong)((long)num * 4L);
			_fn = new IrFunction
			{
				Addr = addr,
				End = _end
			};
			_blockAt = new Dictionary<ulong, Block>();
			_entrySp = new Dictionary<Block, long>();
			_fpOffset = FindFramePointer();
			_fn.FramePointer = _fpOffset;
			_failure = null;
			_tempCounter = 0;
			BuildBlocks();
			LiftBlocks();
			if (_failure != null)
			{
				return Result<IrFunction>.Fail(_failure);
			}
			ResolveJumpTables();
			FinalizeGraph();
			return Result<IrFunction>.Ok(_fn);
		}
		return Result<IrFunction>.Fail($"0x{addr:X} is not mapped.");
	}

	private uint WordAt(ulong pc)
	{
		return _words[(uint)((pc - _start) / 4)];
	}

	private bool InFunction(ulong a)
	{
		if (a >= _start && a < _end)
		{
			return (a & 3) == 0;
		}
		return false;
	}

	private void BuildBlocks()
	{
		SortedSet<ulong> sortedSet = new SortedSet<ulong> { _start };
		for (int i = 0; i < _words.Length; i++)
		{
			ulong num = _start + (ulong)((long)i * 4L);
			uint w = _words[i];
			if (A64.IsBl(w) || A64.IsBlr(w))
			{
				continue;
			}
			ulong? num2 = A64.BranchTarget(num, w);
			if (num2.HasValue)
			{
				ulong valueOrDefault = num2.GetValueOrDefault();
				if (InFunction(valueOrDefault))
				{
					sortedSet.Add(valueOrDefault);
				}
			}
			if (EndsBlock(w) && i + 1 < _words.Length)
			{
				sortedSet.Add(num + 4);
			}
		}
		for (int j = 0; j < _words.Length - 1; j++)
		{
			uint w2 = _words[j];
			if (!A64.IsBl(w2))
			{
				continue;
			}
			ulong num3 = _start + (ulong)((long)j * 4L);
			ulong? num2 = A64.BranchTarget(num3, w2);
			if (num2.HasValue)
			{
				ulong valueOrDefault2 = num2.GetValueOrDefault();
				if (_ctx.IsNoReturn(valueOrDefault2))
				{
					sortedSet.Add(num3 + 4);
				}
			}
		}
		foreach (ulong item in sortedSet)
		{
			Block block = new Block(item);
			_blockAt[item] = block;
			_fn.Blocks.Add(block);
		}
		for (int k = 0; k < _fn.Blocks.Count; k++)
		{
			_fn.Blocks[k].Index = k;
		}
	}

	private static bool EndsBlock(uint w)
	{
		if (!A64.IsB(w) && !A64.IsBCond(w) && !A64.IsCbzCbnz(w) && !A64.IsTbzTbnz(w) && !A64.IsBr(w) && !A64.IsRet(w))
		{
			return IsBrk(w);
		}
		return true;
	}

	private static bool IsBrk(uint w)
	{
		return (w & 0xFFE0001Fu) == 3558866944u;
	}

	private Block? BlockAt(ulong a)
	{
		return _blockAt.GetValueOrDefault(a);
	}

	private long? FindFramePointer()
	{
		long num = 0L;
		long? result = null;
		bool flag = true;
		for (int i = 0; i < _words.Length; i++)
		{
			uint num2 = _words[i];
			uint num3 = (num2 >> 25) & 0xF;
			bool setFlags = ((num3 == 5 || num3 - 8 <= 1 || num3 == 13) ? true : false);
			bool num4 = setFlags;
			if (flag)
			{
				long delta;
				int baseReg;
				long delta2;
				int baseReg2;
				if (IsAddSubImm(num2, out var sub, out var rd, out var rn, out var imm, out setFlags) && rd == 31 && rn == 31)
				{
					num += (sub ? (-imm) : imm);
				}
				else if (IsLdStPairWriteback(num2, out delta, out baseReg) && baseReg == 31)
				{
					num += delta;
				}
				else if (IsLdStImmWriteback(num2, out delta2, out baseReg2) && baseReg2 == 31)
				{
					num += delta2;
				}
			}
			if (num4 && (num2 & 0x1F) == 29 && (num2 & 0x3FE00410) != 977272832)
			{
				if (!flag || result.HasValue || !IsAddSubImm(num2, out var sub2, out var rd2, out var rn2, out var imm2, out var setFlags2) || rd2 != 29 || rn2 != 31 || setFlags2)
				{
					return null;
				}
				result = num + (sub2 ? (-imm2) : imm2);
			}
			if (EndsBlock(num2))
			{
				flag = false;
			}
		}
		return result;
	}

	private void LiftBlocks()
	{
		Queue<Block> queue = new Queue<Block>();
		_entrySp[_fn.Entry] = 0L;
		queue.Enqueue(_fn.Entry);
		HashSet<Block> hashSet = new HashSet<Block>();
		while (queue.Count > 0)
		{
			Block block = queue.Dequeue();
			if (hashSet.Add(block) && block.Stmts.Count <= 0)
			{
				LiftBlock(block, queue);
			}
		}
		long value = 0L;
		foreach (Block item in _fn.Blocks.ToList())
		{
			if (hashSet.Contains(item) || item.Stmts.Count > 0)
			{
				value = _entrySp.GetValueOrDefault(item);
				continue;
			}
			_entrySp.TryAdd(item, value);
			LiftBlock(item, new Queue<Block>());
			hashSet.Add(item);
		}
	}

	private void LiftBlock(Block b, Queue<Block> work)
	{
		_cur = b;
		_spOffset = _entrySp.GetValueOrDefault(b);
		_spKnown = true;
		int num = (int)((b.Addr - _start) / 4);
		bool flag = false;
		for (int i = num; i < _words.Length; i++)
		{
			ulong num2 = _start + (ulong)((long)i * 4L);
			if (i != num && _blockAt.ContainsKey(num2))
			{
				Terminate(new Jump(_blockAt[num2])
				{
					Addr = num2 - 4
				});
				Flow(b, _blockAt[num2], work);
				flag = true;
				break;
			}
			uint w = _words[i];
			if (LiftInstruction(num2, w, work))
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			Terminate(new Unreachable
			{
				Addr = _end,
				Reason = "falls off the end of the function"
			});
		}
	}

	private void Flow(Block from, Block? to, Queue<Block> work)
	{
		if (to != null)
		{
			if (!_entrySp.ContainsKey(to))
			{
				_entrySp[to] = _spOffset;
			}
			work.Enqueue(to);
		}
	}

	private void Emit(Stmt s, ulong pc)
	{
		s.Addr = pc;
		s.Block = _cur;
		_cur.Stmts.Add(s);
	}

	private void Terminate(Terminator t)
	{
		t.Block = _cur;
		_cur.Stmts.Add(t);
	}

	private Var X(int r)
	{
		return _fn.Arch(RegClass.Int, r);
	}

	private Var V(int r)
	{
		return _fn.Arch(RegClass.Float, r);
	}

	private static Const Zero(int bits = 64)
	{
		return new Const(0L, bits);
	}

	private Expr ReadInt(int r, bool wide)
	{
		switch (r)
		{
		case 31:
			return Zero(wide ? 64 : 32);
		case 29:
		{
			long? fpOffset = _fpOffset;
			if (fpOffset.HasValue)
			{
				long valueOrDefault = fpOffset.GetValueOrDefault();
				if (!wide)
				{
					return new Trunc(new StackAddr(valueOrDefault), 32);
				}
				return new StackAddr(valueOrDefault);
			}
			break;
		}
		}
		if (!wide)
		{
			return new Trunc(new VarRef(X(r)), 32);
		}
		return new VarRef(X(r));
	}

	private Expr ReadIntSp(int r, bool wide)
	{
		if (r == 31)
		{
			if (!wide)
			{
				return new Trunc(new StackAddr(_spOffset), 32);
			}
			return new StackAddr(_spOffset);
		}
		return ReadInt(r, wide);
	}

	private void WriteInt(ulong pc, int r, bool wide, Expr value)
	{
		if (r != 31)
		{
			Expr value2 = (wide ? value : ((value.Bits == 32) ? new Ext(Signed: false, 32, value) : new Ext(Signed: false, 32, Narrow(value))));
			Emit(new Assign(X(r), value2), pc);
		}
	}

	private static Expr Narrow(Expr e)
	{
		if (e.Bits != 32)
		{
			return new Trunc(e, 32);
		}
		return e;
	}

	private void WriteIntSp(ulong pc, int r, bool wide, Expr value)
	{
		if (r != 31)
		{
			WriteInt(pc, r, wide, value);
			return;
		}
		if (value is StackAddr stackAddr)
		{
			_spOffset = stackAddr.Offset;
			return;
		}
		_spKnown = false;
		if (_failure == null)
		{
			_failure = $"The stack pointer is set to a computed value at 0x{pc:X} (dynamic stack allocation); this function cannot be decompiled.";
		}
	}

	private Expr ReadFloat(int r, int bits)
	{
		return bits switch
		{
			64 => new VarRef(V(r)), 
			128 => new VarRef(V(r)), 
			_ => new Trunc(new VarRef(V(r)), 32), 
		};
	}

	private void WriteFloat(ulong pc, int r, Expr value)
	{
		Emit(new Assign(V(r), value), pc);
	}

	private bool LiftInstruction(ulong pc, uint w, Queue<Block> work)
	{
		if (A64.IsRet(w))
		{
			Terminate(MakeReturn(pc));
			return true;
		}
		if (A64.IsB(w))
		{
			return LiftB(pc, w, work);
		}
		if (A64.IsBl(w))
		{
			return LiftBl(pc, w, work);
		}
		if (A64.IsBlr(w))
		{
			int r = A64.Rn(w);
			CallStmt s = NewCall(new IndirectTarget(ReadInt(r, wide: true)), pc);
			Emit(s, pc);
			return false;
		}
		if (A64.IsBr(w))
		{
			return LiftBr(pc, w);
		}
		if (A64.IsBCond(w))
		{
			return LiftBCond(pc, w, work);
		}
		if (A64.IsCbzCbnz(w))
		{
			return LiftCbz(pc, w, work);
		}
		if (A64.IsTbzTbnz(w))
		{
			return LiftTbz(pc, w, work);
		}
		if (IsBrk(w))
		{
			Terminate(new Unreachable
			{
				Addr = pc,
				Reason = "brk"
			});
			return true;
		}
		if (IsHintOrBarrier(w))
		{
			return false;
		}
		if ((w & 0xFFFFFFE0u) == 3577466944u)
		{
			WriteInt(pc, (int)(w & 0x1F), wide: true, new Intrinsic("thread_pointer", new List<Expr>()));
			return false;
		}
		switch ((w >> 25) & 0xF)
		{
		case 8u:
		case 9u:
			if (LiftDpImm(pc, w))
			{
				return false;
			}
			break;
		case 4u:
		case 6u:
		case 12u:
		case 14u:
			if (LiftLoadStore(pc, w) || LiftSimd(pc, w))
			{
				return false;
			}
			break;
		case 5u:
		case 13u:
			if (LiftDpReg(pc, w))
			{
				return false;
			}
			break;
		case 7u:
		case 15u:
			if (LiftFp(pc, w) || LiftSimd(pc, w))
			{
				return false;
			}
			break;
		}
		Unlifted(pc, w);
		return false;
	}

	private static bool IsHintOrBarrier(uint w)
	{
		if ((w & 0xFFFFF01Fu) == 3573751839u)
		{
			return true;
		}
		if ((w & 0xFFFFF0FFu) == 3573756095u)
		{
			return true;
		}
		if ((w & 0xFFFFF0FFu) == 3573756063u)
		{
			return true;
		}
		if ((w & 0xFFFFF0FFu) == 3573756127u)
		{
			return true;
		}
		if ((w & 0xFFFFF0FFu) == 3573755999u)
		{
			return true;
		}
		return false;
	}

	private void Unlifted(ulong pc, uint w)
	{
		_fn.Unliftable++;
		AsmStmt asmStmt = new AsmStmt(DisassembleOne(pc, w));
		int num = (int)(w & 0x1F);
		int num2 = (int)((w >> 5) & 0x1F);
		int num3 = (int)((w >> 16) & 0x1F);
		bool flag = ((w >> 26) & 1) == 1;
		if (!flag)
		{
			uint num4 = (w >> 24) & 0xF;
			bool flag2 = num4 - 14 <= 1;
			flag = flag2;
		}
		bool flag3 = flag;
		if (!flag3)
		{
			uint num4 = (w >> 25) & 0xF;
			bool flag2 = ((num4 == 7 || num4 == 15) ? true : false);
			flag3 = flag2;
		}
		if (flag3)
		{
			asmStmt.Reads.Add(new VarRef(V(num2)));
			asmStmt.Reads.Add(new VarRef(V(num3)));
			asmStmt.Reads.Add(new VarRef(V(num)));
			if (num2 != 31)
			{
				asmStmt.Reads.Add(new VarRef(X(num2)));
			}
			asmStmt.Writes.Add(V(num));
		}
		else
		{
			if (num2 != 31)
			{
				asmStmt.Reads.Add(new VarRef(X(num2)));
			}
			if (num3 != 31)
			{
				asmStmt.Reads.Add(new VarRef(X(num3)));
			}
			if (num != 31)
			{
				asmStmt.Reads.Add(new VarRef(X(num)));
				asmStmt.Writes.Add(X(num));
			}
		}
		asmStmt.Reads.Add(new VarRef(Flags));
		Emit(asmStmt, pc);
	}

	private string DisassembleOne(ulong pc, uint w)
	{
		byte[] array = new byte[4];
		BinaryPrimitives.WriteUInt32LittleEndian(array, w);
		IReadOnlyList<Instruction> readOnlyList = Arm64Disassembler.Disassemble(array, pc);
		if (readOnlyList.Count <= 0)
		{
			return $".word 0x{w:x8}";
		}
		return (readOnlyList[0].Mnemonic + " " + readOnlyList[0].OpStr).Trim();
	}

	private bool LiftB(ulong pc, uint w, Queue<Block> work)
	{
		ulong value = A64.BranchTarget(pc, w).Value;
		if (InFunction(value))
		{
			Block block = BlockAt(value);
			if (block != null)
			{
				Terminate(new Jump(block)
				{
					Addr = pc
				});
				Flow(_cur, block, work);
				return true;
			}
		}
		CallStmt callStmt = NewCall(new DirectTarget(value), pc);
		callStmt.IsTailCall = true;
		callStmt.NoReturn = _ctx.IsNoReturn(value);
		Emit(callStmt, pc);
		if (callStmt.NoReturn)
		{
			Terminate(new Unreachable
			{
				Addr = pc,
				Reason = "tail call that does not return"
			});
		}
		else
		{
			Terminate(MakeReturn(pc));
		}
		return true;
	}

	private bool LiftBl(ulong pc, uint w, Queue<Block> work)
	{
		ulong value = A64.BranchTarget(pc, w).Value;
		CallStmt callStmt = NewCall(new DirectTarget(value), pc);
		Emit(callStmt, pc);
		if (_ctx.IsNoReturn(value))
		{
			callStmt.NoReturn = true;
			Terminate(new Unreachable
			{
				Addr = pc,
				Reason = "call does not return"
			});
			return true;
		}
		return false;
	}

	private bool LiftBr(ulong pc, uint w)
	{
		int r = A64.Rn(w);
		Terminate(new IndirectJump(ReadInt(r, wide: true))
		{
			Addr = pc
		});
		return true;
	}

	private bool LiftBCond(ulong pc, uint w, Queue<Block> work)
	{
		ulong value = A64.BranchTarget(pc, w).Value;
		Cc cc = (Cc)(w & 0xF);
		Block block = BlockAt(value);
		Block block2 = BlockAt(pc + 4);
		Expr cond = ((cc == Cc.Al || cc == Cc.Nv) ? ((Expr)new BoolConst(Value: true)) : ((Expr)new CcOf(cc, new VarRef(Flags))));
		if (block == null)
		{
			Block block3 = new Block(value)
			{
				Index = _fn.Blocks.Count
			};
			Block cur = _cur;
			_cur = block3;
			_fn.Blocks.Add(block3);
			CallStmt callStmt = NewCall(new DirectTarget(value), pc);
			callStmt.IsTailCall = true;
			callStmt.NoReturn = _ctx.IsNoReturn(value);
			Emit(callStmt, pc);
			Terminate(callStmt.NoReturn ? ((Terminator)new Unreachable
			{
				Addr = pc
			}) : ((Terminator)MakeReturn(pc)));
			_cur = cur;
			block = block3;
		}
		if (block2 == null)
		{
			Terminate(new Unreachable
			{
				Addr = pc,
				Reason = "conditional branch at the end of the function"
			});
			return true;
		}
		Terminate(new CondJump(cond, block, block2)
		{
			Addr = pc
		});
		Flow(_cur, block, work);
		Flow(_cur, block2, work);
		return true;
	}

	private bool LiftCbz(ulong pc, uint w, Queue<Block> work)
	{
		bool flag = w >> 31 != 0;
		bool flag2 = ((w >> 24) & 1) != 0;
		int r = (int)(w & 0x1F);
		ulong value = A64.BranchTarget(pc, w).Value;
		Block block = BlockAt(value);
		Block block2 = BlockAt(pc + 4);
		if (block == null || block2 == null)
		{
			Terminate(new Unreachable
			{
				Addr = pc,
				Reason = "compare-and-branch leaves the function"
			});
			return true;
		}
		Expr a = ReadInt(r, flag);
		Cmp cond = new Cmp(flag2 ? Cc.Ne : Cc.Eq, a, Zero(flag ? 64 : 32), flag ? 64 : 32);
		Terminate(new CondJump(cond, block, block2)
		{
			Addr = pc
		});
		Flow(_cur, block, work);
		Flow(_cur, block2, work);
		return true;
	}

	private bool LiftTbz(ulong pc, uint w, Queue<Block> work)
	{
		bool flag = ((w >> 24) & 1) != 0;
		int num = (int)((w >> 31 << 5) | ((w >> 19) & 0x1F));
		int r = (int)(w & 0x1F);
		ulong value = A64.BranchTarget(pc, w).Value;
		Block block = BlockAt(value);
		Block block2 = BlockAt(pc + 4);
		if (block == null || block2 == null)
		{
			Terminate(new Unreachable
			{
				Addr = pc,
				Reason = "test-and-branch leaves the function"
			});
			return true;
		}
		Expr a = ReadInt(r, wide: true);
		Bin a2 = new Bin(BinOp.And, a, new Const(1L << num));
		Cmp cond = new Cmp(flag ? Cc.Ne : Cc.Eq, a2, Zero());
		Terminate(new CondJump(cond, block, block2)
		{
			Addr = pc
		});
		Flow(_cur, block, work);
		Flow(_cur, block2, work);
		return true;
	}

	private Return MakeReturn(ulong pc)
	{
		Return obj = new Return
		{
			Addr = pc
		};
		obj.RegValues.Add(new VarRef(X(0)));
		obj.RegValues.Add(new VarRef(X(1)));
		for (int i = 0; i < 4; i++)
		{
			obj.RegValues.Add(new VarRef(V(i)));
		}
		return obj;
	}

	private CallStmt NewCall(CallTarget target, ulong pc)
	{
		CallStmt callStmt = new CallStmt(target)
		{
			Addr = pc,
			StackBase = _spOffset
		};
		for (int num = _cur.Stmts.Count - 1; num >= 0; num--)
		{
			Stmt stmt = _cur.Stmts[num];
			if ((stmt is CallStmt || stmt is AsmStmt) ? true : false)
			{
				break;
			}
			if (stmt is StoreStmt { Address: StackAddr address } storeStmt && address.Offset >= _spOffset && address.Offset < _spOffset + 64)
			{
				storeStmt.CallArgHint = true;
			}
		}
		for (int i = 0; i < 8; i++)
		{
			callStmt.RegArgs.Add(new VarRef(X(i)));
		}
		for (int j = 0; j < 8; j++)
		{
			callStmt.RegArgs.Add(new VarRef(V(j)));
		}
		callStmt.RegArgs.Add(new VarRef(X(8)));
		callStmt.Outputs.Add(X(0));
		callStmt.Outputs.Add(X(1));
		for (int k = 0; k < 4; k++)
		{
			callStmt.Outputs.Add(V(k));
		}
		return callStmt;
	}

	private static bool IsAddSubImm(uint w, out bool sub, out int rd, out int rn, out long imm, out bool setFlags)
	{
		sub = false;
		rd = (rn = 0);
		imm = 0L;
		setFlags = false;
		if ((w & 0x1F000000) != 285212672)
		{
			return false;
		}
		sub = ((w >> 30) & 1) != 0;
		setFlags = ((w >> 29) & 1) != 0;
		imm = (w >> 10) & 0xFFF;
		if (((w >> 22) & 1) != 0)
		{
			imm <<= 12;
		}
		rd = (int)(w & 0x1F);
		rn = (int)((w >> 5) & 0x1F);
		return true;
	}

	private static bool IsLdStPairWriteback(uint w, out long delta, out int baseReg)
	{
		delta = 0L;
		baseReg = 0;
		if ((w & 0x3A000000) != 671088640)
		{
			return false;
		}
		uint num = (w >> 23) & 3;
		if ((num != 1 && num != 3) || 1 == 0)
		{
			return false;
		}
		int num2 = PairScale(w);
		delta = A64.SignExtend((w >> 15) & 0x7F, 7) * num2;
		baseReg = (int)((w >> 5) & 0x1F);
		return true;
	}

	private static bool IsLdStImmWriteback(uint w, out long delta, out int baseReg)
	{
		delta = 0L;
		baseReg = 0;
		if ((w & 0x3B200000) != 939524096)
		{
			return false;
		}
		uint num = (w >> 10) & 3;
		if ((num != 1 && num != 3) || 1 == 0)
		{
			return false;
		}
		delta = A64.SignExtend((w >> 12) & 0x1FF, 9);
		baseReg = (int)((w >> 5) & 0x1F);
		return true;
	}

	private static int PairScale(uint w)
	{
		uint num = w >> 30;
		if (((w >> 26) & 1) != 0)
		{
			return num switch
			{
				0u => 4, 
				1u => 8, 
				_ => 16, 
			};
		}
		return num switch
		{
			0u => 4, 
			2u => 8, 
			_ => 4, 
		};
	}

	private static ulong DecodeBitMask(uint n, uint imms, uint immr, bool wide, out bool valid)
	{
		valid = false;
		uint num = (n << 6) | (~imms & 0x3F);
		if (num == 0)
		{
			return 0uL;
		}
		int num2 = 31 - BitOperations.LeadingZeroCount(num);
		if (num2 < 1)
		{
			return 0uL;
		}
		if (!wide && n != 0)
		{
			return 0uL;
		}
		int num3 = 1 << num2;
		uint num4 = (uint)(num3 - 1);
		uint num5 = imms & num4;
		uint num6 = immr & num4;
		if (num5 == num4)
		{
			return 0uL;
		}
		valid = true;
		ulong num7 = (ulong)((num5 + 1 >= 64) ? (-1) : ((1L << (int)(num5 + 1)) - 1));
		ulong num8 = (ulong)((num3 >= 64) ? (-1) : ((1L << num3) - 1));
		ulong num9 = ((num6 == 0) ? num7 : (((num7 >> (int)num6) | (num7 << (int)(num3 - num6))) & num8));
		ulong num10 = 0uL;
		for (int i = 0; i < 64; i += num3)
		{
			num10 |= num9 << i;
		}
		if (!wide)
		{
			return num10 & 0xFFFFFFFFu;
		}
		return num10;
	}

	private bool LiftDpImm(ulong pc, uint w)
	{
		bool flag = w >> 31 != 0;
		int num = (int)(w & 0x1F);
		int num2 = (int)((w >> 5) & 0x1F);
		int num3 = (flag ? 64 : 32);
		if (((w >> 24) & 0x1F) == 16)
		{
			ulong value = ((w >> 31 != 0) ? A64.AdrpTarget(pc, w) : A64.AdrTarget(pc, w));
			WriteInt(pc, num, wide: true, new Const((long)value));
			return true;
		}
		switch ((w >> 23) & 0x3F)
		{
		case 34u:
		{
			IsAddSubImm(w, out var sub, out var _, out var _, out var imm, out var setFlags);
			Expr a3 = ReadIntSp(num2, flag);
			Expr b2 = new Const(imm, num3);
			if (setFlags)
			{
				Expr value3 = (sub ? ((Expr)new FlagsSub(a3, b2, num3)) : ((Expr)new FlagsAdd(a3, b2, num3)));
				if (num != 31)
				{
					WriteInt(pc, num, flag, new Bin(sub ? BinOp.Sub : BinOp.Add, a3, b2, num3));
				}
				Emit(new Assign(Flags, value3), pc);
				return true;
			}
			Expr value4 = AddConst(a3, sub ? (-imm) : imm, num3);
			if (num == 31)
			{
				WriteIntSp(pc, 31, flag, value4);
				return true;
			}
			WriteInt(pc, num, flag, value4);
			return true;
		}
		case 36u:
		{
			uint num6 = (w >> 29) & 3;
			uint n = (w >> 22) & 1;
			uint immr = (w >> 16) & 0x3F;
			uint imms = (w >> 10) & 0x3F;
			bool valid;
			ulong value2 = DecodeBitMask(n, imms, immr, flag, out valid);
			if (!valid)
			{
				return false;
			}
			Expr a2 = ReadInt(num2, flag);
			Const obj = new Const((long)value2, num3);
			BinOp binOp;
			switch (num6)
			{
			case 0u:
			case 3u:
				binOp = BinOp.And;
				break;
			case 1u:
				binOp = BinOp.Or;
				break;
			default:
				binOp = BinOp.Xor;
				break;
			}
			BinOp op = binOp;
			if (num6 == 3)
			{
				Emit(new Assign(Flags, new FlagsTest(a2, obj, num3)), pc);
			}
			if (num6 == 3 && num == 31)
			{
				return true;
			}
			if (num == 31)
			{
				if (_failure == null)
				{
					_failure = $"The stack pointer is set to a computed value at 0x{pc:X} (dynamic stack allocation); this function cannot be decompiled.";
				}
				return true;
			}
			WriteInt(pc, num, flag, (num2 == 31 && num6 == 1) ? ((Expr)obj) : ((Expr)new Bin(op, a2, obj, num3)));
			return true;
		}
		case 37u:
		{
			uint num7 = (w >> 29) & 3;
			int num8 = (int)((w >> 21) & 3);
			ulong num9 = (w >> 5) & 0xFFFF;
			if (!flag && num8 > 1)
			{
				return false;
			}
			int num10 = num8 * 16;
			switch (num7)
			{
			case 0u:
			{
				ulong num11 = ~(num9 << num10);
				WriteInt(pc, num, flag, new Const((long)(flag ? num11 : ((uint)num11)), num3));
				return true;
			}
			case 2u:
				WriteInt(pc, num, flag, new Const((long)(num9 << num10), num3));
				return true;
			case 3u:
			{
				long value5 = ~(65535L << num10);
				Expr a4 = ReadInt(num, flag);
				Bin a5 = new Bin(BinOp.And, a4, new Const(value5, num3), num3);
				WriteInt(pc, num, flag, new Bin(BinOp.Or, a5, new Const((long)(num9 << num10), num3), num3));
				return true;
			}
			default:
				return false;
			}
		}
		case 38u:
			return LiftBitfield(pc, w);
		case 39u:
		{
			int num4 = (int)((w >> 16) & 0x1F);
			int num5 = (int)((w >> 10) & 0x3F);
			if (num2 == num4)
			{
				WriteInt(pc, num, flag, new Bin(BinOp.Ror, ReadInt(num2, flag), new Const(num5, 32), num3));
				return true;
			}
			Bin a = new Bin(BinOp.Shl, ReadInt(num2, flag), new Const(num3 - num5, 32), num3);
			Bin b = new Bin(BinOp.LShr, ReadInt(num4, flag), new Const(num5, 32), num3);
			WriteInt(pc, num, flag, new Bin(BinOp.Or, a, b, num3));
			return true;
		}
		default:
			return false;
		}
	}

	private static Expr AddConst(Expr a, long imm, int width)
	{
		if (a is StackAddr stackAddr && width == 64)
		{
			return new StackAddr(stackAddr.Offset + imm);
		}
		if (imm == 0L)
		{
			return a;
		}
		if (imm >= 0)
		{
			return new Bin(BinOp.Add, a, new Const(imm, width), width);
		}
		return new Bin(BinOp.Sub, a, new Const(-imm, width), width);
	}

	private bool LiftBitfield(ulong pc, uint w)
	{
		bool flag = w >> 31 != 0;
		uint num = (w >> 29) & 3;
		uint num2 = (w >> 16) & 0x3F;
		uint num3 = (w >> 10) & 0x3F;
		int r = (int)(w & 0x1F);
		int r2 = (int)((w >> 5) & 0x1F);
		int num4 = (flag ? 64 : 32);
		Expr expr = ReadInt(r2, flag);
		if (num == 1)
		{
			Expr a = ReadInt(r, flag);
			int num5;
			int num6;
			int num7;
			if (num3 >= num2)
			{
				num5 = (int)(num3 - num2 + 1);
				num6 = 0;
				num7 = (int)num2;
			}
			else
			{
				num5 = (int)(num3 + 1);
				num6 = num4 - (int)num2;
				num7 = 0;
			}
			long num8 = ((num5 >= 64) ? (-1) : ((1L << num5) - 1));
			long num9 = num8 << num6;
			Expr a2 = ((num7 == 0) ? expr : new Bin(BinOp.LShr, expr, new Const(num7, 32), num4));
			Expr expr2 = new Bin(BinOp.And, a2, new Const(num8, num4), num4);
			if (num6 != 0)
			{
				expr2 = new Bin(BinOp.Shl, expr2, new Const(num6, 32), num4);
			}
			Expr a3 = new Bin(BinOp.And, a, new Const(~num9, num4), num4);
			WriteInt(pc, r, flag, new Bin(BinOp.Or, a3, expr2, num4));
			return true;
		}
		bool flag2 = num == 0;
		if (num3 == (uint)(num4 - 1))
		{
			BinOp op = (flag2 ? BinOp.AShr : BinOp.LShr);
			WriteInt(pc, r, flag, new Bin(op, expr, new Const(num2, 32), num4));
			return true;
		}
		if (num3 + 1 == num2)
		{
			WriteInt(pc, r, flag, new Bin(BinOp.Shl, expr, new Const(num4 - 1 - (int)num3, 32), num4));
			return true;
		}
		bool flag3 = num2 == 0;
		if (flag3)
		{
			bool flag4 = ((num3 == 7 || num3 == 15 || num3 == 31) ? true : false);
			flag3 = flag4;
		}
		if (flag3)
		{
			int fromBits = (int)(num3 + 1);
			Ext ext = new Ext(flag2, fromBits, expr);
			if (flag)
			{
				WriteInt(pc, r, wide: true, ext);
			}
			else
			{
				WriteInt(pc, r, wide: false, new Trunc(ext, 32));
			}
			return true;
		}
		if (num3 >= num2)
		{
			int num10 = (int)(num3 - num2 + 1);
			Expr a4 = ((num2 == 0) ? expr : new Bin(flag2 ? BinOp.AShr : BinOp.LShr, expr, new Const(num2, 32), num4));
			if (flag2)
			{
				WriteInt(pc, r, flag, flag ? ((Expr)new Ext(Signed: true, num10, a4)) : ((Expr)new Trunc(new Ext(Signed: true, num10, a4), 32)));
			}
			else
			{
				long value = ((num10 >= 64) ? (-1) : ((1L << num10) - 1));
				WriteInt(pc, r, flag, new Bin(BinOp.And, a4, new Const(value, num4), num4));
			}
			return true;
		}
		int num11 = (int)(num3 + 1);
		int num12 = num4 - (int)num2;
		long value2 = ((num11 >= 64) ? (-1) : ((1L << num11) - 1));
		Expr a5 = new Bin(BinOp.And, expr, new Const(value2, num4), num4);
		if (flag2)
		{
			a5 = (flag ? ((Expr)new Ext(Signed: true, num11, expr)) : ((Expr)new Trunc(new Ext(Signed: true, num11, expr), 32)));
		}
		WriteInt(pc, r, flag, new Bin(BinOp.Shl, a5, new Const(num12, 32), num4));
		return true;
	}

	private bool LiftDpReg(ulong pc, uint w)
	{
		bool flag = w >> 31 != 0;
		int width = (flag ? 64 : 32);
		int num = (int)(w & 0x1F);
		int num2 = (int)((w >> 5) & 0x1F);
		int num3 = (int)((w >> 16) & 0x1F);
		if ((w & 0x1F000000) == 167772160)
		{
			uint num4 = (w >> 29) & 3;
			bool flag2 = ((w >> 21) & 1) != 0;
			int num5 = (int)((w >> 22) & 3);
			int num6 = (int)((w >> 10) & 0x3F);
			if (!flag && num6 > 31)
			{
				return false;
			}
			Expr expr = ApplyShift(ReadInt(num3, flag), num5, num6, width);
			if (flag2)
			{
				expr = new Un(UnOp.Not, expr, width);
			}
			Expr a = ReadInt(num2, flag);
			if (num4 == 1 && num2 == 31 && !flag2 && num6 == 0 && num5 == 0)
			{
				WriteInt(pc, num, flag, flag ? ReadInt(num3, wide: true) : ReadInt(num3, wide: false));
				return true;
			}
			if (num4 == 1 && num2 == 31 && flag2)
			{
				WriteInt(pc, num, flag, new Un(UnOp.Not, ApplyShift(ReadInt(num3, flag), num5, num6, width), width));
				return true;
			}
			BinOp op;
			switch (num4)
			{
			case 0u:
			case 3u:
				op = BinOp.And;
				break;
			case 1u:
				op = BinOp.Or;
				break;
			default:
				op = BinOp.Xor;
				break;
			}
			Bin value = new Bin(op, a, expr, width);
			if (num4 == 3)
			{
				Emit(new Assign(Flags, new FlagsTest(a, expr, width)), pc);
				if (num == 31)
				{
					return true;
				}
			}
			WriteInt(pc, num, flag, value);
			return true;
		}
		if ((w & 0x1F200000) == 184549376)
		{
			bool sub = ((w >> 30) & 1) != 0;
			bool setFlags = ((w >> 29) & 1) != 0;
			int num7 = (int)((w >> 22) & 3);
			int num8 = (int)((w >> 10) & 0x3F);
			if (num7 == 3 || (!flag && num8 > 31))
			{
				return false;
			}
			Expr a2 = ReadInt(num2, flag);
			Expr b = ApplyShift(ReadInt(num3, flag), num7, num8, width);
			return EmitAddSub(pc, num, flag, sub, setFlags, a2, b);
		}
		if ((w & 0x1F200000) == 186646528)
		{
			bool flag3 = ((w >> 30) & 1) != 0;
			bool flag4 = ((w >> 29) & 1) != 0;
			int option = (int)((w >> 13) & 7);
			int shift = (int)((w >> 10) & 7);
			Expr a3 = ReadIntSp(num2, flag);
			Expr expr2 = ApplyExtend(ReadInt(num3, flag), option, shift, flag);
			if (num == 31 && !flag4)
			{
				if (num2 == 31 && expr2 is Const obj && _spKnown)
				{
					_spOffset += (flag3 ? (-obj.Value) : obj.Value);
					return true;
				}
				return false;
			}
			return EmitAddSub(pc, num, flag, flag3, flag4, a3, expr2);
		}
		if ((w & 0x1FE00000) == 436207616)
		{
			return false;
		}
		if ((w & 0x3FE00410) == 977272832)
		{
			bool num9 = ((w >> 30) & 1) != 0;
			bool num10 = ((w >> 11) & 1) != 0;
			Cc cc = (Cc)((w >> 12) & 0xF);
			int nzcv = (int)(w & 0xF);
			Expr a4 = ReadInt(num2, flag);
			Expr b2 = (num10 ? new Const((w >> 16) & 0x1F, width) : ReadInt(num3, flag));
			Expr ifTrue = (num9 ? ((Expr)new FlagsSub(a4, b2, width)) : ((Expr)new FlagsAdd(a4, b2, width)));
			CcOf cond = new CcOf(cc, new VarRef(Flags));
			Emit(new Assign(Flags, new FlagsSelect(cond, ifTrue, new FlagsConst(nzcv))), pc);
			return true;
		}
		bool flag5;
		int num11;
		Cc cc2;
		CcOf cond2;
		Expr ifTrue2;
		Expr expr3;
		Expr expr4;
		if ((w & 0x3FE00800) == 444596224)
		{
			flag5 = ((w >> 30) & 1) != 0;
			num11 = (int)((w >> 10) & 1);
			cc2 = (Cc)((w >> 12) & 0xF);
			cond2 = new CcOf(cc2, new VarRef(Flags));
			ifTrue2 = ReadInt(num2, flag);
			expr3 = ReadInt(num3, flag);
			if (!flag5)
			{
				if (num11 != 0)
				{
					if (num11 != 1)
					{
						goto IL_03e8;
					}
					expr4 = new Bin(BinOp.Add, expr3, new Const(1L, width), width);
				}
				else
				{
					expr4 = expr3;
				}
			}
			else
			{
				if (num11 != 0)
				{
					goto IL_03e8;
				}
				expr4 = new Un(UnOp.Not, expr3, width);
			}
			goto IL_03f3;
		}
		if ((w & 0x5FE00000) == 448790528)
		{
			uint num12 = (w >> 10) & 0x3F;
			Expr a5 = ReadInt(num2, flag);
			Expr b3 = ReadInt(num3, flag);
			switch (num12)
			{
			case 2u:
				WriteInt(pc, num, flag, new Bin(BinOp.UDiv, a5, b3, width));
				return true;
			case 3u:
				WriteInt(pc, num, flag, new Bin(BinOp.SDiv, a5, b3, width));
				return true;
			case 8u:
				WriteInt(pc, num, flag, new Bin(BinOp.Shl, a5, b3, width));
				return true;
			case 9u:
				WriteInt(pc, num, flag, new Bin(BinOp.LShr, a5, b3, width));
				return true;
			case 10u:
				WriteInt(pc, num, flag, new Bin(BinOp.AShr, a5, b3, width));
				return true;
			case 11u:
				WriteInt(pc, num, flag, new Bin(BinOp.Ror, a5, b3, width));
				return true;
			default:
				return false;
			}
		}
		if ((w & 0x5FE00000) == 1522532352)
		{
			uint num13 = (w >> 10) & 0x3F;
			Expr a6 = ReadInt(num2, flag);
			switch (num13)
			{
			case 0u:
				WriteInt(pc, num, flag, new Un(UnOp.Rbit, a6, width));
				return true;
			case 2u:
				if (!flag)
				{
					WriteInt(pc, num, flag, new Un(UnOp.Rev, a6, width));
					return true;
				}
				break;
			case 3u:
				if (flag)
				{
					WriteInt(pc, num, flag, new Un(UnOp.Rev, a6, width));
					return true;
				}
				break;
			case 4u:
				WriteInt(pc, num, flag, new Un(UnOp.Clz, a6, width));
				return true;
			case 5u:
				WriteInt(pc, num, flag, new Un(UnOp.Cls, a6, width));
				return true;
			}
			return false;
		}
		if ((w & 0x7F000000) == 452984832)
		{
			uint num14 = (w >> 21) & 7;
			uint num15 = (w >> 15) & 1;
			int num16 = (int)((w >> 10) & 0x1F);
			Expr a7 = ReadInt(num2, flag);
			Expr expr5 = ReadInt(num3, flag);
			Expr a8 = ReadInt(num16, flag);
			switch (num14)
			{
			case 0u:
			{
				Expr expr7 = new Bin(BinOp.Mul, a7, expr5, width);
				Expr value3 = ((num16 != 31) ? new Bin((num15 != 0) ? BinOp.Sub : BinOp.Add, a8, expr7, width) : ((num15 == 0) ? expr7 : new Un(UnOp.Neg, expr7, width)));
				WriteInt(pc, num, flag, value3);
				return true;
			}
			case 1u:
			case 5u:
			{
				bool signed = num14 == 1;
				Expr a9 = new Ext(signed, 32, a7);
				Expr b4 = new Ext(signed, 32, expr5);
				Expr expr6 = new Bin(BinOp.Mul, a9, b4);
				Expr a10 = ReadInt(num16, wide: true);
				Expr value2 = ((num16 != 31) ? new Bin((num15 != 0) ? BinOp.Sub : BinOp.Add, a10, expr6) : ((num15 == 0) ? expr6 : new Un(UnOp.Neg, expr6)));
				WriteInt(pc, num, wide: true, value2);
				return true;
			}
			case 2u:
				if (num15 == 0 && flag)
				{
					WriteInt(pc, num, wide: true, new Bin(BinOp.SMulH, ReadInt(num2, wide: true), ReadInt(num3, wide: true)));
					return true;
				}
				break;
			case 6u:
				if (num15 == 0 && flag)
				{
					WriteInt(pc, num, wide: true, new Bin(BinOp.UMulH, ReadInt(num2, wide: true), ReadInt(num3, wide: true)));
					return true;
				}
				break;
			}
			return false;
		}
		return false;
		IL_03f3:
		Expr ifFalse = expr4;
		if (num2 == 31 && num3 == 31 && !flag5 && num11 == 1)
		{
			WriteInt(pc, num, flag, new Select(new CcOf(Invert(cc2), new VarRef(Flags)), new Const(1L, width), new Const(0L, width)));
			return true;
		}
		if (num2 == 31 && num3 == 31 && flag5 && num11 == 0)
		{
			WriteInt(pc, num, flag, new Select(new CcOf(Invert(cc2), new VarRef(Flags)), new Const(-1L, width), new Const(0L, width)));
			return true;
		}
		WriteInt(pc, num, flag, new Select(cond2, ifTrue2, ifFalse));
		return true;
		IL_03e8:
		expr4 = new Un(UnOp.Neg, expr3, width);
		goto IL_03f3;
	}

	private static Cc Invert(Cc cc)
	{
		return cc ^ Cc.Ne;
	}

	private bool EmitAddSub(ulong pc, int rd, bool sf, bool sub, bool setFlags, Expr a, Expr b)
	{
		int width = (sf ? 64 : 32);
		Bin value = new Bin(sub ? BinOp.Sub : BinOp.Add, a, b, width);
		if (setFlags)
		{
			if (rd != 31)
			{
				WriteInt(pc, rd, sf, value);
			}
			Emit(new Assign(Flags, sub ? ((Expr)new FlagsSub(a, b, width)) : ((Expr)new FlagsAdd(a, b, width))), pc);
			return true;
		}
		if (rd == 31)
		{
			return false;
		}
		WriteInt(pc, rd, sf, value);
		return true;
	}

	private Expr ApplyShift(Expr value, int type, int amount, int width)
	{
		if (amount == 0 && type != 3)
		{
			return value;
		}
		Const b = new Const(amount, 32);
		return type switch
		{
			0 => new Bin(BinOp.Shl, value, b, width), 
			1 => new Bin(BinOp.LShr, value, b, width), 
			2 => new Bin(BinOp.AShr, value, b, width), 
			_ => new Bin(BinOp.Ror, value, b, width), 
		};
	}

	private Expr ApplyExtend(Expr value, int option, int shift, bool wide)
	{
		Expr expr = option switch
		{
			0 => new Ext(Signed: false, 8, value), 
			1 => new Ext(Signed: false, 16, value), 
			2 => wide ? new Ext(Signed: false, 32, value) : value, 
			4 => new Ext(Signed: true, 8, value), 
			5 => new Ext(Signed: true, 16, value), 
			6 => new Ext(Signed: true, 32, value), 
			_ => value, 
		};
		if (shift != 0)
		{
			expr = new Bin(BinOp.Shl, expr, new Const(shift, 32), wide ? 64 : 32);
		}
		return expr;
	}

	private Expr Address(int baseReg, long offset)
	{
		if (baseReg == 31 && _spKnown)
		{
			return new StackAddr(_spOffset + offset);
		}
		if (baseReg == 29)
		{
			long? fpOffset = _fpOffset;
			if (fpOffset.HasValue)
			{
				long valueOrDefault = fpOffset.GetValueOrDefault();
				return new StackAddr(valueOrDefault + offset);
			}
		}
		Expr expr = ReadIntSp(baseReg, wide: true);
		if (offset != 0L)
		{
			return new Bin(BinOp.Add, expr, new Const(offset));
		}
		return expr;
	}

	private void MoveBase(ulong pc, int baseReg, long delta)
	{
		switch (baseReg)
		{
		case 31:
			if (_spKnown)
			{
				_spOffset += delta;
			}
			return;
		case 29:
		{
			long? fpOffset = _fpOffset;
			if (fpOffset.HasValue)
			{
				return;
			}
			break;
		}
		}
		Emit(new Assign(X(baseReg), new Bin(BinOp.Add, new VarRef(X(baseReg)), new Const(delta))), pc);
	}

	private bool LiftLoadStore(ulong pc, uint w)
	{
		if ((w & 0x3B000000) == 402653184)
		{
			uint num = w >> 30;
			bool num2 = ((w >> 26) & 1) != 0;
			int num3 = (int)(w & 0x1F);
			ulong value = A64.LdrLiteralTarget(pc, w);
			if (num2)
			{
				EmitFloatLoad(pc, num3, new Const((long)value), num switch
				{
					0u => 4, 
					1u => 8, 
					_ => 16, 
				});
				return true;
			}
			if (num == 3)
			{
				return true;
			}
			Load value2 = new Load(new Const((long)value), (num == 1) ? 8 : 4, num == 2);
			WriteInt(pc, num3, num != 0, value2);
			return true;
		}
		uint num4;
		bool flag;
		bool flag2;
		int num6;
		int num7;
		int num8;
		int num9;
		long num10;
		bool flag3;
		bool flag4;
		Expr expr;
		if ((w & 0x3A000000) == 671088640)
		{
			num4 = w >> 30;
			flag = ((w >> 26) & 1) != 0;
			flag2 = ((w >> 22) & 1) != 0;
			uint num5 = (w >> 23) & 3;
			if (num5 == 0)
			{
				return false;
			}
			num6 = (int)(w & 0x1F);
			num7 = (int)((w >> 10) & 0x1F);
			num8 = (int)((w >> 5) & 0x1F);
			num9 = PairScale(w);
			num10 = A64.SignExtend((w >> 15) & 0x7F, 7) * num9;
			flag3 = num5 == 3;
			flag4 = num5 == 1;
			if (flag2 && !flag && num6 == num7)
			{
				return false;
			}
			expr = null;
			if (flag2 && !flag && num8 != 31 && (num8 == num6 || num8 == num7))
			{
				if (num8 == 29)
				{
					long? fpOffset = _fpOffset;
					if (fpOffset.HasValue)
					{
						goto IL_0175;
					}
				}
				Var var = NewTemp();
				Emit(new Assign(var, new VarRef(X(num8))), pc);
				expr = new VarRef(var);
			}
			goto IL_0175;
		}
		uint num11;
		bool flag5;
		uint num12;
		int num13;
		int num14;
		int num15;
		bool flag7;
		long delta;
		bool flag8;
		bool flag9;
		Expr addr;
		if ((w & 0x3B000000) == 956301312 || (w & 0x3B000000) == 939524096)
		{
			num11 = w >> 30;
			flag5 = ((w >> 26) & 1) != 0;
			num12 = (w >> 22) & 3;
			num13 = (int)(w & 0x1F);
			num14 = (int)((w >> 5) & 0x1F);
			bool flag6 = (w & 0x3B000000) == 956301312;
			if (!flag5 && num11 == 3 && num12 == 2)
			{
				return true;
			}
			num15 = ((flag5 && num11 == 0 && (num12 & 2) != 0) ? 16 : (1 << (int)num11));
			flag7 = (flag5 ? ((num12 & 1) != 0) : (num12 != 0));
			delta = 0L;
			flag8 = false;
			flag9 = false;
			if (flag6)
			{
				long num16 = (w >> 10) & 0xFFF;
				addr = Address(num14, num16 * num15);
			}
			else
			{
				uint num17 = (w >> 10) & 3;
				if (((w >> 21) & 1) != 0)
				{
					if (num17 != 2)
					{
						return false;
					}
					int r = (int)((w >> 16) & 0x1F);
					int option = (int)((w >> 13) & 7);
					int shift = ((((w >> 12) & 1) != 0) ? BitOperations.Log2((uint)num15) : 0);
					Expr b = ApplyExtend(ReadInt(r, wide: true), option, shift, wide: true);
					addr = new Bin(BinOp.Add, Address(num14, 0L), b);
				}
				else
				{
					long num18 = A64.SignExtend((w >> 12) & 0x1FF, 9);
					switch (num17)
					{
					case 0u:
						addr = Address(num14, num18);
						break;
					case 1u:
						flag9 = true;
						delta = num18;
						addr = Address(num14, 0L);
						break;
					case 3u:
						flag8 = true;
						delta = num18;
						addr = null;
						break;
					default:
						return false;
					}
				}
			}
			if (flag7 && !flag5 && num14 == num13 && num14 != 31)
			{
				if (num14 == 29)
				{
					long? fpOffset = _fpOffset;
					if (fpOffset.HasValue)
					{
						goto IL_049c;
					}
				}
				if (flag8 || flag9)
				{
					return false;
				}
			}
			goto IL_049c;
		}
		if ((w & 0x3F000000) == 134217728)
		{
			uint num19 = w >> 30;
			bool flag10 = ((w >> 22) & 1) != 0;
			bool num20 = ((w >> 23) & 1) != 0;
			bool flag11 = ((w >> 21) & 1) != 0;
			int r2 = (int)(w & 0x1F);
			int baseReg = (int)((w >> 5) & 0x1F);
			int bytes = 1 << (int)num19;
			if (num20 && !flag11 && ((w >> 10) & 0x1F) == 31 && ((w >> 16) & 0x1F) == 31)
			{
				if (flag10)
				{
					WriteInt(pc, r2, num19 == 3, new Load(Address(baseReg, 0L), bytes));
				}
				else
				{
					Emit(new StoreStmt(Address(baseReg, 0L), ReadInt(r2, num19 == 3), bytes), pc);
				}
				return true;
			}
		}
		return false;
		IL_049c:
		if (flag8)
		{
			MoveBase(pc, num14, delta);
			addr = Address(num14, 0L);
		}
		if (flag5)
		{
			if (flag7)
			{
				EmitFloatLoad(pc, num13, addr, num15);
			}
			else
			{
				Emit(new StoreStmt(addr, ReadFloatReg(num13, num15), num15, isFloat: true), pc);
			}
		}
		else if (flag7)
		{
			bool flag12 = num12 >= 2;
			bool flag13 = num12 == 2 || num11 == 3;
			Load load = new Load(addr, num15, flag12);
			WriteInt(pc, num13, flag13, (flag12 && !flag13) ? ((Expr)new Trunc(load, 32)) : ((Expr)load));
		}
		else
		{
			Emit(new StoreStmt(addr, ReadInt(num13, num11 == 3), num15), pc);
		}
		if (flag9)
		{
			MoveBase(pc, num14, delta);
		}
		return true;
		IL_0175:
		if (flag3)
		{
			MoveBase(pc, num8, num10);
		}
		long num21 = ((flag3 || flag4) ? 0 : num10);
		Expr addr2 = (((object)expr == null) ? Address(num8, num21) : ((num21 == 0L) ? expr : new Bin(BinOp.Add, expr, new Const(num21))));
		Expr addr3 = (((object)expr == null) ? Address(num8, num21 + num9) : new Bin(BinOp.Add, expr, new Const(num21 + num9)));
		if (flag)
		{
			if (flag2)
			{
				EmitFloatLoad(pc, num6, addr2, num9);
				EmitFloatLoad(pc, num7, addr3, num9);
			}
			else
			{
				Emit(new StoreStmt(addr2, ReadFloatReg(num6, num9), num9, isFloat: true), pc);
				Emit(new StoreStmt(addr3, ReadFloatReg(num7, num9), num9, isFloat: true), pc);
			}
		}
		else if (flag2)
		{
			bool flag14 = num4 == 1;
			bool wide = num4 == 2 || flag14;
			WriteInt(pc, num6, wide, new Load(addr2, num9, flag14));
			WriteInt(pc, num7, wide, new Load(addr3, num9, flag14));
		}
		else
		{
			Emit(new StoreStmt(addr2, ReadInt(num6, num4 == 2), num9), pc);
			Emit(new StoreStmt(addr3, ReadInt(num7, num4 == 2), num9), pc);
		}
		if (flag4)
		{
			MoveBase(pc, num8, num10);
		}
		return true;
	}

	private static Expr LaneConstant(uint bits)
	{
		uint num = (bits >> 23) & 0xFF;
		if ((num == 0 || num == 255) ? true : false)
		{
			return new Const((int)bits, 32);
		}
		return new FConst(BitConverter.Int32BitsToSingle((int)bits), IsDouble: false);
	}

	private Expr ReadFloatReg(int r, int bytes)
	{
		switch (bytes)
		{
		case 4:
			return new Trunc(new VarRef(V(r)), 32);
		case 8:
			return new Trunc(new VarRef(V(r)), 64);
		case 1:
		case 2:
			return new Trunc(new VarRef(V(r)), bytes * 8);
		default:
			return new VarRef(V(r));
		}
	}

	private void EmitFloatLoad(ulong pc, int rt, Expr addr, int bytes)
	{
		Emit(new Assign(V(rt), new Load(addr, bytes, Signed: false, IsFloat: true)), pc);
	}

	private bool LiftFp(ulong pc, uint w)
	{
		if ((w & 0x5E000000) != 503316480)
		{
			return false;
		}
		uint num = (w >> 22) & 3;
		if (num > 1)
		{
			return false;
		}
		bool flag = num == 1;
		int num2 = (flag ? 64 : 32);
		int r = (int)(w & 0x1F);
		int r2 = (int)((w >> 5) & 0x1F);
		int r3 = (int)((w >> 16) & 0x1F);
		Expr expr = FloatVar(r2, flag);
		Expr expr2 = FloatVar(r3, flag);
		if ((w & 0x7F20FC00) == 505413632)
		{
			bool flag2 = w >> 31 != 0;
			uint num3 = (w >> 19) & 3;
			uint num4 = (w >> 16) & 7;
			if (num3 == 0 && num4 == 2)
			{
				Emit(new Assign(V(r), new Cvt(CvtKind.SIntToFloat, ReadInt(r2, flag2), num2, flag2 ? 64 : 32)), pc);
				return true;
			}
			if (num3 == 0 && num4 == 3)
			{
				Emit(new Assign(V(r), new Cvt(CvtKind.UIntToFloat, ReadInt(r2, flag2), num2, flag2 ? 64 : 32)), pc);
				return true;
			}
			if ((num3 == 3 && num4 == 0) || (num3 == 0 && num4 == 0) || (num3 == 1 && num4 == 0) || (num3 == 2 && num4 == 0))
			{
				CvtKind kind = CvtKind.FloatToSInt;
				WriteInt(pc, r, flag2, new Cvt(kind, num3 switch
				{
					3u => expr, 
					1u => new FUn(FOp.Ceil, expr, flag), 
					2u => new FUn(FOp.Floor, expr, flag), 
					_ => new FUn(FOp.Round, expr, flag), 
				}, flag2 ? 64 : 32, num2));
				return true;
			}
			if ((num3 == 3 && num4 == 1) || (num3 == 0 && num4 == 1) || (num3 == 1 && num4 == 1) || (num3 == 2 && num4 == 1))
			{
				WriteInt(pc, r, flag2, new Cvt(CvtKind.FloatToUInt, num3 switch
				{
					3u => expr, 
					1u => new FUn(FOp.Ceil, expr, flag), 
					2u => new FUn(FOp.Floor, expr, flag), 
					_ => new FUn(FOp.Round, expr, flag), 
				}, flag2 ? 64 : 32, num2));
				return true;
			}
			if (num3 == 0 && num4 == 6)
			{
				WriteInt(pc, r, flag2, new Cvt(CvtKind.FloatToBits, expr, flag2 ? 64 : 32, num2));
				return true;
			}
			if (num3 == 0 && num4 == 7)
			{
				Emit(new Assign(V(r), new Cvt(CvtKind.BitsToFloat, ReadInt(r2, flag2), num2, flag2 ? 64 : 32)), pc);
				return true;
			}
			return false;
		}
		if ((w & 0xFF207C00u) == 505430016 || (w & 0xFF207C00u) == 505430016)
		{
			switch ((w >> 15) & 0x3F)
			{
			case 0u:
				Emit(new Assign(V(r), expr), pc);
				return true;
			case 1u:
				Emit(new Assign(V(r), new FUn(FOp.Abs, expr, flag)), pc);
				return true;
			case 2u:
				Emit(new Assign(V(r), new FUn(FOp.Neg, expr, flag)), pc);
				return true;
			case 3u:
				Emit(new Assign(V(r), new FUn(FOp.Sqrt, expr, flag)), pc);
				return true;
			case 4u:
				if (flag)
				{
					Emit(new Assign(V(r), new Cvt(CvtKind.FloatToFloat, expr, 32, 64)), pc);
					return true;
				}
				break;
			case 5u:
				if (!flag)
				{
					Emit(new Assign(V(r), new Cvt(CvtKind.FloatToFloat, expr, 64, 32)), pc);
					return true;
				}
				break;
			case 8u:
				Emit(new Assign(V(r), new FUn(FOp.Round, expr, flag)), pc);
				return true;
			case 9u:
				Emit(new Assign(V(r), new FUn(FOp.Ceil, expr, flag)), pc);
				return true;
			case 10u:
				Emit(new Assign(V(r), new FUn(FOp.Floor, expr, flag)), pc);
				return true;
			case 11u:
				Emit(new Assign(V(r), new FUn(FOp.Trunc, expr, flag)), pc);
				return true;
			case 12u:
				Emit(new Assign(V(r), new FUn(FOp.Round, expr, flag)), pc);
				return true;
			case 14u:
			case 15u:
				Emit(new Assign(V(r), new FUn(FOp.Round, expr, flag)), pc);
				return true;
			}
			return false;
		}
		if ((w & 0xFF20FC07u) == 505421824 || (w & 0xFF20FC07u) == 505421840)
		{
			Expr b = ((((w >> 3) & 1) != 0) ? new FConst(0.0, flag) : expr2);
			Emit(new Assign(Flags, new FlagsFloat(expr, b, flag)), pc);
			return true;
		}
		if ((w & 0xFF200C00u) == 505414656)
		{
			byte cc = (byte)((w >> 12) & 0xF);
			int nzcv = (int)(w & 0xF);
			CcOf cond = new CcOf((Cc)cc, new VarRef(Flags));
			Emit(new Assign(Flags, new FlagsSelect(cond, new FlagsFloat(expr, expr2, flag), new FlagsConst(nzcv))), pc);
			return true;
		}
		if ((w & 0xFF200C00u) == 505415680)
		{
			Expr expr3;
			switch ((w >> 12) & 0xF)
			{
			case 0u:
				expr3 = new FBin(FOp.Mul, expr, expr2, flag);
				break;
			case 1u:
				expr3 = new FBin(FOp.Div, expr, expr2, flag);
				break;
			case 2u:
				expr3 = new FBin(FOp.Add, expr, expr2, flag);
				break;
			case 3u:
				expr3 = new FBin(FOp.Sub, expr, expr2, flag);
				break;
			case 4u:
			case 6u:
				expr3 = new FBin(FOp.Max, expr, expr2, flag);
				break;
			case 5u:
			case 7u:
				expr3 = new FBin(FOp.Min, expr, expr2, flag);
				break;
			case 8u:
				expr3 = new FUn(FOp.Neg, new FBin(FOp.Mul, expr, expr2, flag), flag);
				break;
			default:
				expr3 = null;
				break;
			}
			Expr expr4 = expr3;
			if ((object)expr4 == null)
			{
				return false;
			}
			Emit(new Assign(V(r), expr4), pc);
			return true;
		}
		if ((w & 0xFF200C00u) == 505416704)
		{
			Cc cc2 = (Cc)((w >> 12) & 0xF);
			Emit(new Assign(V(r), new Select(new CcOf(cc2, new VarRef(Flags)), expr, expr2)), pc);
			return true;
		}
		if ((w & 0xFF201FE0u) == 505417728)
		{
			int imm = (int)((w >> 13) & 0xFF);
			Emit(new Assign(V(r), new FConst(ExpandFpImm(imm), flag)), pc);
			return true;
		}
		if ((w & 0xFF000000u) == 520093696)
		{
			bool num5 = ((w >> 21) & 1) != 0;
			bool flag3 = ((w >> 15) & 1) != 0;
			int r4 = (int)((w >> 10) & 0x1F);
			Expr expr5 = FloatVar(r4, flag);
			FBin fBin = new FBin(FOp.Mul, expr, expr2, flag);
			Expr expr3 = ((!num5) ? (flag3 ? new FBin(FOp.Sub, expr5, fBin, flag) : new FBin(FOp.Add, expr5, fBin, flag)) : (flag3 ? ((Expr)new FBin(FOp.Sub, fBin, expr5, flag)) : ((Expr)new FUn(FOp.Neg, new FBin(FOp.Add, expr5, fBin, flag), flag))));
			Expr value = expr3;
			Emit(new Assign(V(r), value), pc);
			return true;
		}
		return false;
	}

	private Expr FloatVar(int r, bool dbl)
	{
		if (!dbl)
		{
			return new Trunc(new VarRef(V(r)), 32);
		}
		return new Trunc(new VarRef(V(r)), 64);
	}

	private static double ExpandFpImm(int imm8)
	{
		int num = (imm8 >> 7) & 1;
		int num2 = (imm8 >> 4) & 7;
		int num3 = imm8 & 0xF;
		double num4 = (1.0 + (double)num3 / 16.0) * Math.Pow(2.0, num2 switch
		{
			0 => 1, 
			1 => 2, 
			2 => 3, 
			3 => 4, 
			4 => -3, 
			5 => -2, 
			6 => -1, 
			_ => 0, 
		});
		if (num != 1)
		{
			return num4;
		}
		return 0.0 - num4;
	}

	private bool LiftSimd(ulong pc, uint w)
	{
		int rd = (int)(w & 0x1F);
		int rn = (int)((w >> 5) & 0x1F);
		int rm = (int)((w >> 16) & 0x1F);
		bool flag = ((w >> 30) & 1) != 0;
		int lanes = (flag ? 4 : 2);
		Func<int, Expr> func2;
		if ((w & 0x9F000000u) == 234881024)
		{
			if ((w & 0x9FE08400u) == 234882048)
			{
				uint num = (w >> 16) & 0x1F;
				uint num2 = (w >> 11) & 0xF;
				bool flag2 = ((w >> 29) & 1) != 0;
				if ((num & 7) != 4)
				{
					return false;
				}
				int idx = (int)(num >> 3);
				if (!flag2 && num2 == 0)
				{
					Set(new Pack(Map((int _) => L(rn, idx))));
					return true;
				}
				if (!flag2 && num2 == 1)
				{
					Cvt v = new Cvt(CvtKind.BitsToFloat, ReadInt(rn, wide: false), 32, 32);
					Set(new Pack(Map((int _) => v)));
					return true;
				}
				if (!flag2 && num2 == 3 && flag)
				{
					Cvt value = new Cvt(CvtKind.BitsToFloat, ReadInt(rn, wide: false), 32, 32);
					List<Expr> list = Map((int i4) => L(rd, i4));
					list[idx] = value;
					Set(new Pack(list));
					return true;
				}
				if (flag2 && flag)
				{
					int i = (int)(num2 >> 2);
					List<Expr> list2 = Map((int i4) => L(rd, i4));
					list2[idx] = L(rn, i);
					Set(new Pack(list2));
					return true;
				}
				if (!flag2 && num2 == 7 && !flag)
				{
					WriteInt(pc, rd, wide: false, new Cvt(CvtKind.FloatToBits, L(rn, idx), 32, 32));
					return true;
				}
				return false;
			}
			if ((w & 0x9F200400u) == 236979200)
			{
				bool flag3 = ((w >> 29) & 1) != 0;
				uint num3 = (w >> 22) & 3;
				uint num4 = (w >> 11) & 0x1F;
				if (num4 == 3 && !flag3 && num3 == 2 && rn == rm)
				{
					Set(flag ? ((Expr)new VarRef(V(rn))) : ((Expr)new Trunc(new VarRef(V(rn)), 64)));
					return true;
				}
				if (num4 < 24 || (num3 & 1) != 0)
				{
					return false;
				}
				bool flag4 = (num3 & 2) != 0;
				Func<int, Expr> func = null;
				if (!flag3 && !flag4 && num4 == 26)
				{
					func = (int i4) => new FBin(FOp.Add, L(rn, i4), L(rm, i4), IsDouble: false);
				}
				else if (!flag3 && flag4 && num4 == 26)
				{
					func = (int i4) => new FBin(FOp.Sub, L(rn, i4), L(rm, i4), IsDouble: false);
				}
				else if (flag3 && !flag4 && num4 == 27)
				{
					func = (int i4) => new FBin(FOp.Mul, L(rn, i4), L(rm, i4), IsDouble: false);
				}
				else if (flag3 && !flag4 && num4 == 31)
				{
					func = (int i4) => new FBin(FOp.Div, L(rn, i4), L(rm, i4), IsDouble: false);
				}
				else if (!flag3 && !flag4 && num4 == 30)
				{
					func = (int i4) => new FBin(FOp.Max, L(rn, i4), L(rm, i4), IsDouble: false);
				}
				else if (!flag3 && flag4 && num4 == 30)
				{
					func = (int i4) => new FBin(FOp.Min, L(rn, i4), L(rm, i4), IsDouble: false);
				}
				else if (flag3 && flag4 && num4 == 26)
				{
					func = (int i4) => new FUn(FOp.Abs, new FBin(FOp.Sub, L(rn, i4), L(rm, i4), IsDouble: false), IsDouble: false);
				}
				else if (!flag3 && !flag4 && num4 == 25)
				{
					func = (int i4) => new FBin(FOp.Add, L(rd, i4), new FBin(FOp.Mul, L(rn, i4), L(rm, i4), IsDouble: false), IsDouble: false);
				}
				else if (!flag3 && flag4 && num4 == 25)
				{
					func = (int i4) => new FBin(FOp.Sub, L(rd, i4), new FBin(FOp.Mul, L(rn, i4), L(rm, i4), IsDouble: false), IsDouble: false);
				}
				if (func != null)
				{
					Set(new Pack(Map(func)));
					return true;
				}
				if (flag3 && !flag4 && num4 == 26)
				{
					List<Expr> list3 = new List<Expr>();
					for (int num5 = 0; num5 < lanes; num5 += 2)
					{
						list3.Add(new FBin(FOp.Add, L(rn, num5), L(rn, num5 + 1), IsDouble: false));
					}
					for (int num6 = 0; num6 < lanes; num6 += 2)
					{
						list3.Add(new FBin(FOp.Add, L(rm, num6), L(rm, num6 + 1), IsDouble: false));
					}
					while (list3.Count < 4)
					{
						list3.Add(Zero());
					}
					Set(new Pack(list3));
					return true;
				}
				return false;
			}
			if ((w & 0x9F3E0C00u) == 236980224)
			{
				bool flag5 = ((w >> 29) & 1) != 0;
				uint num7 = (w >> 22) & 3;
				uint num8 = (w >> 12) & 0x1F;
				if ((num7 & 1) != 0 || (num7 & 2) == 0)
				{
					return false;
				}
				if (!flag5)
				{
					if (num8 != 15)
					{
						goto IL_057a;
					}
					func2 = (int i4) => new FUn(FOp.Abs, L(rn, i4), IsDouble: false);
				}
				else if (num8 != 15)
				{
					if (num8 != 31)
					{
						goto IL_057a;
					}
					func2 = (int i4) => new FUn(FOp.Sqrt, L(rn, i4), IsDouble: false);
				}
				else
				{
					func2 = (int i4) => new FUn(FOp.Neg, L(rn, i4), IsDouble: false);
				}
				goto IL_057d;
			}
			return false;
		}
		if ((w & 0x9FF80400u) == 251659264)
		{
			uint num9 = (w >> 12) & 0xF;
			bool flag6 = ((w >> 29) & 1) != 0;
			int num10 = (int)((((w >> 16) & 7) << 5) | ((w >> 5) & 0x1F));
			bool flag7 = num10 == 0;
			if (flag7)
			{
				bool flag8 = !flag6;
				if (flag8)
				{
					bool flag9;
					switch (num9)
					{
					case 0u:
					case 2u:
					case 4u:
					case 6u:
					case 8u:
					case 10u:
					case 12u:
					case 14u:
						flag9 = true;
						break;
					default:
						flag9 = false;
						break;
					}
					flag8 = flag9;
				}
				flag7 = flag8 || (flag6 && num9 == 14);
			}
			if (flag7)
			{
				Set(new Pack(Map((int _) => Zero())));
				return true;
			}
			switch (num9)
			{
			case 0u:
			case 2u:
			case 4u:
			case 6u:
				flag7 = true;
				break;
			default:
				flag7 = false;
				break;
			}
			if (flag7)
			{
				uint num11 = (uint)(num10 << (int)(8 * (num9 >> 1)));
				if (flag6)
				{
					num11 = ~num11;
				}
				Expr f32 = LaneConstant(num11);
				Set(new Pack(Map((int _) => f32)));
				return true;
			}
			if (num9 == 14 && flag6)
			{
				ulong v2 = 0uL;
				for (int num12 = 0; num12 < 8; num12++)
				{
					if (((num10 >> num12) & 1) != 0)
					{
						v2 |= (ulong)(255L << 8 * num12);
					}
				}
				Set(new Pack(Map((int num17) => LaneConstant((uint)((num17 % 2 == 0) ? v2 : (v2 >> 32))))));
				return true;
			}
			if (num9 == 15 && !flag6 && ((w >> 11) & 1) == 0)
			{
				FConst f33 = new FConst(ExpandFpImm(num10), IsDouble: false);
				Set(new Pack(Map((int _) => f33)));
				return true;
			}
			return false;
		}
		if ((w & 0xDF000400u) == 1593835520)
		{
			uint num13 = (w >> 22) & 3;
			uint num14 = (w >> 12) & 0xF;
			bool flag10 = ((w >> 29) & 1) != 0;
			if (num13 != 2 || flag10)
			{
				return false;
			}
			int i2 = (int)((((w >> 11) & 1) << 1) | ((w >> 21) & 1));
			int reg = (int)((((w >> 20) & 1) << 4) | ((w >> 16) & 0xF));
			Expr a = new Trunc(new VarRef(V(rn)), 32);
			Expr b = L(reg, i2);
			Expr expr = num14 switch
			{
				9u => new FBin(FOp.Mul, a, b, IsDouble: false), 
				1u => new FBin(FOp.Add, new Trunc(new VarRef(V(rd)), 32), new FBin(FOp.Mul, a, b, IsDouble: false), IsDouble: false), 
				5u => new FBin(FOp.Sub, new Trunc(new VarRef(V(rd)), 32), new FBin(FOp.Mul, a, b, IsDouble: false), IsDouble: false), 
				_ => null, 
			};
			if ((object)expr == null)
			{
				return false;
			}
			Set(expr);
			return true;
		}
		if ((w & 0x9F000400u) == 251658240)
		{
			bool flag11 = ((w >> 29) & 1) != 0;
			uint num15 = (w >> 22) & 3;
			uint num16 = (w >> 12) & 0xF;
			if (num15 != 2)
			{
				return false;
			}
			int i3 = (int)((((w >> 11) & 1) << 1) | ((w >> 21) & 1));
			int reg2 = (int)((((w >> 20) & 1) << 4) | ((w >> 16) & 0xF));
			Expr elem = L(reg2, i3);
			if (flag11)
			{
				goto IL_099a;
			}
			if (num16 != 1)
			{
				if (num16 != 5)
				{
					if (num16 != 9)
					{
						goto IL_099a;
					}
					func2 = (int i4) => new FBin(FOp.Mul, L(rn, i4), elem, IsDouble: false);
				}
				else
				{
					func2 = (int i4) => new FBin(FOp.Sub, L(rd, i4), new FBin(FOp.Mul, L(rn, i4), elem, IsDouble: false), IsDouble: false);
				}
			}
			else
			{
				func2 = (int i4) => new FBin(FOp.Add, L(rd, i4), new FBin(FOp.Mul, L(rn, i4), elem, IsDouble: false), IsDouble: false);
			}
			goto IL_099d;
		}
		if ((w & 0xDF000000u) == 1577058304)
		{
			bool flag12 = ((w >> 29) & 1) != 0;
			if ((w & 0xDFE0FC00u) == 1577059328 && ((w >> 16) & 7) == 4)
			{
				Set(L(rn, (int)((w >> 19) & 3)));
				return true;
			}
			if (flag12 && (w & 0xDFA0FC00u) == 1587598336)
			{
				bool flag13 = ((w >> 22) & 1) != 0;
				Expr a2 = (flag13 ? new Trunc(new VarRef(V(rn)), 64) : new Trunc(new VarRef(V(rn)), 32));
				Expr b2 = (flag13 ? new Trunc(new VarRef(V(rm)), 64) : new Trunc(new VarRef(V(rm)), 32));
				Set(new FUn(FOp.Abs, new FBin(FOp.Sub, a2, b2, flag13), flag13));
				return true;
			}
			if (flag12 && (w & 0xDFBFFC00u) == 1580259328 && ((w >> 22) & 1) == 0)
			{
				Set(new FBin(FOp.Add, L(rn, 0), L(rn, 1), IsDouble: false));
				return true;
			}
			if (!flag12 && (w & 0xDFBFFC00u) == 1579276288 && ((w >> 22) & 1) == 0)
			{
				Set(new Cvt(CvtKind.SIntToFloat, new Cvt(CvtKind.FloatToBits, L(rn, 0), 32, 32), 32, 32));
				return true;
			}
			return false;
		}
		if ((w & 0xBFFFF000u) == 222347264 && ((w >> 10) & 3) == 2)
		{
			Load v3 = new Load(Address(rn, 0L), 4, Signed: false, IsFloat: true);
			Set(new Pack(Map((int _) => v3)));
			return true;
		}
		return false;
		IL_099d:
		Func<int, Expr> func3 = func2;
		if (func3 == null)
		{
			return false;
		}
		Set(new Pack(Map(func3)));
		return true;
		IL_057a:
		func2 = null;
		goto IL_057d;
		IL_057d:
		Func<int, Expr> func4 = func2;
		if (func4 == null)
		{
			return false;
		}
		Set(new Pack(Map(func4)));
		return true;
		IL_099a:
		func2 = null;
		goto IL_099d;
		Expr L(int r, int index)
		{
			return new Lane(new VarRef(V(r)), index);
		}
		List<Expr> Map(Func<int, Expr> func5)
		{
			List<Expr> list4 = new List<Expr>();
			for (int j = 0; j < 4; j++)
			{
				list4.Add((j < lanes) ? func5(j) : Zero());
			}
			return list4;
		}
		void Set(Expr e)
		{
			Emit(new Assign(V(rd), e), pc);
		}
		static Expr Zero()
		{
			return new FConst(0.0, IsDouble: false);
		}
	}

	private void ResolveJumpTables()
	{
		foreach (Block item2 in _fn.Blocks.ToList())
		{
			if (item2.Term is IndirectJump indirectJump)
			{
				if (TryResolveSwitch(item2, indirectJump, out SwitchJump result, out Expr indexExpr) && result != null)
				{
					Var var = NewTemp();
					Assign item = new Assign(var, indexExpr)
					{
						Addr = item2.Addr,
						Block = item2
					};
					item2.Stmts.Insert(0, item);
					result.Value = new VarRef(var);
					List<Stmt> stmts = item2.Stmts;
					stmts[stmts.Count - 1] = result;
					result.Block = item2;
					result.Addr = indirectJump.Addr;
				}
				else
				{
					CallStmt callStmt = NewCall(new IndirectTarget(indirectJump.Target), indirectJump.Addr);
					callStmt.IsTailCall = true;
					callStmt.Block = item2;
					List<Stmt> stmts2 = item2.Stmts;
					stmts2[stmts2.Count - 1] = callStmt;
					Return obj = MakeReturn(indirectJump.Addr);
					obj.Block = item2;
					item2.Stmts.Add(obj);
				}
			}
		}
	}

	private bool TryResolveSwitch(Block b, IndirectJump ij, out SwitchJump? result, out Expr? indexExpr)
	{
		result = null;
		indexExpr = null;
		Dictionary<int, Expr> dictionary = new Dictionary<int, Expr>();
		foreach (Stmt stmt in b.Stmts)
		{
			if (stmt is Assign assign && assign.Dst.Class == RegClass.Int)
			{
				dictionary[assign.Dst.Reg] = Subst(assign.Value, dictionary);
			}
			else if (stmt is CallStmt)
			{
				return false;
			}
		}
		if (!MatchJumpTable(Simplify.Fold(Subst(ij.Target, dictionary)), out ulong tableBase, out int entrySize, out bool signedEntries, out ulong relativeTo, out int scale, out Expr index))
		{
			return false;
		}
		int num = -1;
		Block block = null;
		foreach (Block block3 in _fn.Blocks)
		{
			if (block3.Term is CondJump condJump && (condJump.IfFalse == b || condJump.IfTrue == b) && FindBound(block3, condJump, b, index, out int count, out Block defaultBlock))
			{
				num = count;
				block = defaultBlock;
				break;
			}
		}
		if (num <= 0 || num > 4096 || block == null)
		{
			return false;
		}
		List<Block> list = new List<Block>();
		int num2 = 0;
		while (num2 < num)
		{
			ulong addr = tableBase + (ulong)(num2 * entrySize);
			ReadOnlyMemory<byte>? readOnlyMemory = _image.ReadAt(addr, entrySize);
			if (readOnlyMemory.HasValue)
			{
				ReadOnlyMemory<byte> valueOrDefault = readOnlyMemory.GetValueOrDefault();
				if (valueOrDefault.Length >= entrySize)
				{
					long num3 = entrySize switch
					{
						1 => signedEntries ? ((long)(sbyte)valueOrDefault.Span[0]) : ((long)valueOrDefault.Span[0]), 
						2 => signedEntries ? ((long)BinaryPrimitives.ReadInt16LittleEndian(valueOrDefault.Span)) : ((long)BinaryPrimitives.ReadUInt16LittleEndian(valueOrDefault.Span)), 
						_ => signedEntries ? ((long)BinaryPrimitives.ReadInt32LittleEndian(valueOrDefault.Span)) : ((long)BinaryPrimitives.ReadUInt32LittleEndian(valueOrDefault.Span)), 
					};
					ulong a = relativeTo + (ulong)(num3 * scale);
					Block block2 = BlockAt(a);
					if (block2 == null)
					{
						return false;
					}
					list.Add(block2);
					num2++;
					continue;
				}
			}
			return false;
		}
		indexExpr = new Trunc(index, 32);
		result = new SwitchJump(new Const(0L), list, block);
		return true;
	}

	private static Expr Subst(Expr e, Dictionary<int, Expr> env)
	{
		return ExprUtil.Map(e, delegate(Expr n)
		{
			if (n is VarRef varRef)
			{
				Var var = varRef.Var;
				if (var != null && var.Class == RegClass.Int && env.TryGetValue(varRef.Var.Reg, out Expr value))
				{
					return value;
				}
			}
			return n;
		});
	}

	private static bool MatchJumpTable(Expr target, out ulong tableBase, out int entrySize, out bool signedEntries, out ulong relativeTo, out int scale, out Expr? index)
	{
		tableBase = 0uL;
		entrySize = 0;
		signedEntries = false;
		relativeTo = 0uL;
		scale = 1;
		index = null;
		if (!(target is Bin { Op: BinOp.Add } bin))
		{
			return false;
		}
		(Expr, Expr)[] array = new(Expr, Expr)[2]
		{
			(bin.A, bin.B),
			(bin.B, bin.A)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (e, expr) = array[i];
			if (Simplify.Fold(e) is Const obj)
			{
				Expr expr2 = expr;
				int num = 1;
				if (expr2 is Bin { Op: BinOp.Shl, B: Const b } bin2)
				{
					num = 1 << (int)b.Value;
					expr2 = bin2.A;
				}
				while ((expr2 is Ext || expr2 is Trunc) ? true : false)
				{
					expr2 = ((expr2 is Ext ext) ? ext.A : ((Trunc)expr2).A);
				}
				if (expr2 is Load load && SplitIndexedAddress(load.Addr, load.Bytes, out ulong tableBase2, out Expr index2))
				{
					tableBase = tableBase2;
					entrySize = load.Bytes;
					signedEntries = load.Signed;
					relativeTo = (ulong)obj.Value;
					scale = num;
					index = index2;
					return true;
				}
			}
		}
		return false;
	}

	private static bool SplitIndexedAddress(Expr addr, int entryBytes, out ulong tableBase, out Expr? index)
	{
		tableBase = 0uL;
		index = null;
		if (!(Simplify.Fold(addr) is Bin { Op: BinOp.Add } bin))
		{
			return false;
		}
		(Expr, Expr)[] array = new(Expr, Expr)[2]
		{
			(bin.A, bin.B),
			(bin.B, bin.A)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (e, expr) = array[i];
			if (Simplify.Fold(e) is Const obj)
			{
				Expr expr2 = expr;
				if (expr2 is Bin { Op: BinOp.Shl, B: Const b } bin2 && 1 << (int)b.Value == entryBytes)
				{
					expr2 = bin2.A;
				}
				else if (entryBytes != 1)
				{
					continue;
				}
				while ((expr2 is Ext || expr2 is Trunc) ? true : false)
				{
					expr2 = ((expr2 is Ext ext) ? ext.A : ((Trunc)expr2).A);
				}
				tableBase = (ulong)obj.Value;
				index = expr2;
				return true;
			}
		}
		return false;
	}

	private bool FindBound(Block pred, CondJump cj, Block dispatch, Expr index, out int count, out Block? defaultBlock)
	{
		count = 0;
		defaultBlock = null;
		if (!(cj.Cond is CcOf ccOf))
		{
			return false;
		}
		int num = -1;
		for (int i = 0; i < pred.Stmts.Count; i++)
		{
			if (pred.Stmts[i] is Assign assign)
			{
				Var dst = assign.Dst;
				if (dst != null && dst.Class == RegClass.Flags)
				{
					num = i;
				}
			}
		}
		if (num < 0)
		{
			return false;
		}
		if (!(((Assign)pred.Stmts[num]).Value is FlagsSub flagsSub))
		{
			return false;
		}
		if (!(Simplify.Fold(flagsSub.B) is Const obj))
		{
			return false;
		}
		Expr expr = Strip(flagsSub.A);
		Expr expr2 = Strip(index);
		VarRef cv = expr as VarRef;
		if ((object)cv == null || !(expr2 is VarRef varRef) || cv.Var.Class != varRef.Var.Class || cv.Var.Reg != varRef.Var.Reg)
		{
			return false;
		}
		for (int j = num + 1; j < pred.Stmts.Count; j++)
		{
			if (pred.Stmts[j].Defs().Any((Var d) => d.Class == cv.Var.Class && d.Reg == cv.Var.Reg))
			{
				return false;
			}
		}
		using (List<Stmt>.Enumerator enumerator = dispatch.Stmts.GetEnumerator())
		{
			while (enumerator.MoveNext() && (!(enumerator.Current is Assign assign2) || assign2.Dst.Class != cv.Var.Class || assign2.Dst.Reg != cv.Var.Reg))
			{
			}
		}
		bool num2 = cj.IfFalse == dispatch;
		Block block = (num2 ? cj.IfTrue : cj.IfFalse);
		long value = obj.Value;
		if (num2)
		{
			switch (ccOf.Cc)
			{
			case Cc.Hi:
			case Cc.Gt:
				count = (int)value + 1;
				break;
			case Cc.Hs:
			case Cc.Ge:
				count = (int)value;
				break;
			default:
				return false;
			}
		}
		else
		{
			switch (ccOf.Cc)
			{
			case Cc.Ls:
			case Cc.Le:
				count = (int)value + 1;
				break;
			case Cc.Lo:
			case Cc.Lt:
				count = (int)value;
				break;
			default:
				return false;
			}
		}
		defaultBlock = block;
		return count > 0;
	}

	private static Expr Strip(Expr e)
	{
		while (true)
		{
			if (e is Ext ext)
			{
				e = ext.A;
				continue;
			}
			if (!(e is Trunc trunc))
			{
				break;
			}
			e = trunc.A;
		}
		return e;
	}

	private void FinalizeGraph()
	{
		foreach (Block block2 in _fn.Blocks)
		{
			block2.Succs.Clear();
			block2.Preds.Clear();
		}
		foreach (Block block3 in _fn.Blocks)
		{
			Terminator term = block3.Term;
			if (!(term is Jump jump))
			{
				if (!(term is CondJump condJump))
				{
					if (!(term is SwitchJump switchJump))
					{
						continue;
					}
					foreach (Block @case in switchJump.Cases)
					{
						Link(block3, @case);
					}
					Link(block3, switchJump.Default);
				}
				else
				{
					Link(block3, condJump.IfTrue);
					if (condJump.IfFalse != condJump.IfTrue)
					{
						Link(block3, condJump.IfFalse);
					}
				}
			}
			else
			{
				Link(block3, jump.Target);
			}
		}
		HashSet<Block> reach = new HashSet<Block>();
		Stack<Block> stack = new Stack<Block>();
		stack.Push(_fn.Entry);
		while (stack.Count > 0)
		{
			Block block = stack.Pop();
			if (!reach.Add(block))
			{
				continue;
			}
			foreach (Block succ in block.Succs)
			{
				stack.Push(succ);
			}
		}
		int num = _fn.Blocks.Count - reach.Count;
		if (num > 0)
		{
			_fn.Blocks.RemoveAll((Block b) => !reach.Contains(b));
			foreach (Block block4 in _fn.Blocks)
			{
				block4.Preds.RemoveAll((Block p) => !reach.Contains(p));
			}
			_fn.Notes.Add($"{num} unreachable block(s) omitted (exception handlers and dead code)");
		}
		for (int num2 = 0; num2 < _fn.Blocks.Count; num2++)
		{
			_fn.Blocks[num2].Index = num2;
		}
	}

	private static void Link(Block from, Block to)
	{
		if (!from.Succs.Contains(to))
		{
			from.Succs.Add(to);
		}
		if (!to.Preds.Contains(from))
		{
			to.Preds.Add(from);
		}
	}
}
